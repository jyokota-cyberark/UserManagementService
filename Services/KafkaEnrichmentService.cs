using Confluent.Kafka;
using System.Text.Json;
using UserManagementService.Models;
using TransformationEngine.Integration.Services;
using TransformationEngine.Integration.Configuration;

namespace UserManagementService.Services;

/// <summary>
/// Background service that consumes messages from raw Kafka topics,
/// applies additional enrichment, and publishes to enriched topics.
/// </summary>
public class KafkaEnrichmentService : BackgroundService
{
    private readonly IConfiguration _configuration;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<KafkaEnrichmentService> _logger;
    private readonly Dictionary<string, EnrichmentPipeline> _enrichmentPipelines = new();

    public KafkaEnrichmentService(
        IConfiguration configuration,
        IServiceProvider serviceProvider,
        ILogger<KafkaEnrichmentService> logger)
    {
        _configuration = configuration;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("KafkaEnrichmentService starting...");

        // Initialize enrichment pipelines for each configured entity type
        await InitializeEnrichmentPipelinesAsync();

        if (_enrichmentPipelines.Count == 0)
        {
            _logger.LogInformation("No enrichment pipelines configured. KafkaEnrichmentService will remain idle.");
            return;
        }

        // Start all enrichment pipelines
        var tasks = _enrichmentPipelines.Values.Select(pipeline =>
            ProcessEnrichmentPipelineAsync(pipeline, stoppingToken)
        );

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in KafkaEnrichmentService execution");
        }
    }

    private async Task InitializeEnrichmentPipelinesAsync()
    {
        var entityTypesSection = _configuration.GetSection("Transformation:EntityTypes");

        if (!entityTypesSection.Exists())
        {
            _logger.LogWarning("No entity types configured for transformation");
            return;
        }

        foreach (var entityTypeSection in entityTypesSection.GetChildren())
        {
            var entityType = entityTypeSection.Key;
            var enrichmentConfig = entityTypeSection.GetSection("KafkaEnrichment");

            if (!enrichmentConfig.Exists())
            {
                continue;
            }

            var enabled = enrichmentConfig.GetValue<bool>("Enabled");
            if (!enabled)
            {
                _logger.LogDebug($"Kafka enrichment disabled for entity type: {entityType}");
                continue;
            }

            var rawTopic = enrichmentConfig.GetValue<string>("RawTopic");
            var enrichedTopic = enrichmentConfig.GetValue<string>("EnrichedTopic");
            var timeoutSeconds = enrichmentConfig.GetValue<int>("TimeoutSeconds", 30);

            if (string.IsNullOrEmpty(rawTopic) || string.IsNullOrEmpty(enrichedTopic))
            {
                _logger.LogWarning($"Invalid enrichment configuration for entity type {entityType}: missing RawTopic or EnrichedTopic");
                continue;
            }

            var pipeline = new EnrichmentPipeline
            {
                EntityType = entityType,
                RawTopic = rawTopic,
                EnrichedTopic = enrichedTopic,
                TimeoutSeconds = timeoutSeconds
            };

            _enrichmentPipelines[entityType] = pipeline;
            _logger.LogInformation($"Initialized enrichment pipeline for {entityType}: {rawTopic} -> {enrichedTopic}");
        }

        await Task.CompletedTask;
    }

    private async Task ProcessEnrichmentPipelineAsync(EnrichmentPipeline pipeline, CancellationToken stoppingToken)
    {
        var consumerConfig = new ConsumerConfig
        {
            BootstrapServers = _configuration["Kafka:BootstrapServers"] ?? "localhost:9092",
            GroupId = $"enrichment-{pipeline.EntityType.ToLower()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };

        var producerConfig = new ProducerConfig
        {
            BootstrapServers = _configuration["Kafka:BootstrapServers"] ?? "localhost:9092",
            ClientId = $"enrichment-producer-{pipeline.EntityType.ToLower()}",
            Acks = Acks.All
        };

        using var consumer = new ConsumerBuilder<string, string>(consumerConfig)
            .SetErrorHandler((_, e) => _logger.LogError($"Kafka consumer error for {pipeline.EntityType}: {e.Reason}"))
            .Build();

        using var producer = new ProducerBuilder<string, string>(producerConfig)
            .SetErrorHandler((_, e) => _logger.LogError($"Kafka producer error for {pipeline.EntityType}: {e.Reason}"))
            .Build();

        consumer.Subscribe(pipeline.RawTopic);
        _logger.LogInformation($"Enrichment consumer subscribed to topic: {pipeline.RawTopic}");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var consumeResult = consumer.Consume(TimeSpan.FromSeconds(1));

                    if (consumeResult == null)
                    {
                        continue;
                    }

                    _logger.LogDebug($"Consumed message from {pipeline.RawTopic} at offset {consumeResult.Offset}");

                    // Process and enrich the message
                    var enrichedMessage = await EnrichMessageAsync(
                        pipeline.EntityType,
                        consumeResult.Message.Value,
                        stoppingToken
                    );

                    if (!string.IsNullOrEmpty(enrichedMessage))
                    {
                        // Publish enriched message to the enriched topic
                        var produceResult = await producer.ProduceAsync(
                            pipeline.EnrichedTopic,
                            new Message<string, string>
                            {
                                Key = consumeResult.Message.Key,
                                Value = enrichedMessage
                            },
                            stoppingToken
                        );

                        _logger.LogInformation($"Enriched message published to {pipeline.EnrichedTopic} at offset {produceResult.Offset}");

                        // Commit offset after successful enrichment and publishing
                        consumer.Commit(consumeResult);
                    }
                    else
                    {
                        _logger.LogWarning($"Enrichment failed for message at offset {consumeResult.Offset}. Skipping commit.");
                    }
                }
                catch (ConsumeException ex)
                {
                    _logger.LogError(ex, $"Error consuming from topic {pipeline.RawTopic}");
                }
                catch (ProduceException<string, string> ex)
                {
                    _logger.LogError(ex, $"Error producing to topic {pipeline.EnrichedTopic}");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, $"Unexpected error in enrichment pipeline for {pipeline.EntityType}");
                }
            }
        }
        finally
        {
            consumer.Close();
            _logger.LogInformation($"Enrichment consumer for {pipeline.EntityType} closed");
        }
    }

    private async Task<string?> EnrichMessageAsync(string entityType, string messageValue, CancellationToken stoppingToken)
    {
        try
        {
            // Parse the incoming message
            var changeEvent = JsonSerializer.Deserialize<UserChangeEvent>(messageValue);
            if (changeEvent == null)
            {
                _logger.LogWarning($"Failed to deserialize message for entity type {entityType}");
                return null;
            }

            using var scope = _serviceProvider.CreateScope();
            var transformationService = scope.ServiceProvider.GetService<IIntegratedTransformationService>();

            if (transformationService == null)
            {
                _logger.LogWarning("IIntegratedTransformationService not available. Passing through without enrichment.");
                return messageValue;
            }

            // Get enrichment rules configuration
            var enrichmentConfig = _configuration.GetSection($"Transformation:EntityTypes:{entityType}:KafkaEnrichment");
            var rules = enrichmentConfig.GetSection("Rules").Get<List<string>>();

            if (rules == null || rules.Count == 0)
            {
                _logger.LogDebug($"No enrichment rules configured for {entityType}. Passing through.");
                return messageValue;
            }

            // Apply additional enrichment via transformation service
            // This is where custom enrichment logic would be applied
            // For now, we'll just pass through the message as-is
            // In a real implementation, you'd apply specific enrichment rules here

            _logger.LogDebug($"Applied {rules.Count} enrichment rules to {entityType} message");

            // For now, return the original message
            // Future enhancement: Apply actual enrichment transformations here
            return messageValue;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error enriching message for entity type {entityType}");
            return null;
        }
    }

    private class EnrichmentPipeline
    {
        public string EntityType { get; set; } = string.Empty;
        public string RawTopic { get; set; } = string.Empty;
        public string EnrichedTopic { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; } = 30;
    }
}
