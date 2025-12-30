using Confluent.Kafka;
using System.Text.Json;
using UserManagementService.Models;
using TransformationEngine.Integration.Configuration;

namespace UserManagementService.Services;

public interface IKafkaProducerService
{
    Task PublishUserChangeEventAsync(UserChangeEvent userEvent);
    bool IsKafkaConfigured { get; }
    DateTime? LastSuccessfulPublish { get; }
    DateTime? LastFailedPublish { get; }
}

public class KafkaProducerService : IKafkaProducerService, IDisposable
{
    private IProducer<string, string>? _producer;
    private readonly string _topic;
    private readonly ILogger<KafkaProducerService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly object _lock = new object();
    private bool _producerInitialized = false;

    public bool IsKafkaConfigured { get; private set; } = true;
    public DateTime? LastSuccessfulPublish { get; private set; }
    public DateTime? LastFailedPublish { get; private set; }

    public KafkaProducerService(
        IConfiguration configuration,
        ILogger<KafkaProducerService> logger,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _topic = configuration["Kafka:Topic"] ?? "user-changes";

        // Producer is NOT created here - only when actually needed!
        _logger.LogDebug("KafkaProducerService initialized (producer will be created on demand)");
    }

    private IProducer<string, string> GetOrCreateProducer()
    {
        lock (_lock)
        {
            if (_producer == null && !_producerInitialized)
            {
                _logger.LogInformation("Creating Kafka producer connection (lazy initialization)");
                
                var config = new ProducerConfig
                {
                    BootstrapServers = _configuration["Kafka:BootstrapServers"] ?? "localhost:9092",
                    ClientId = "user-producer",
                    Acks = Acks.All,
                    MessageTimeoutMs = 5000,
                    SocketTimeoutMs = 5000,
                    RequestTimeoutMs = 5000
                };

                _producer = new ProducerBuilder<string, string>(config)
                    .SetErrorHandler((_, e) => _logger.LogError($"Kafka Error: {e.Reason}"))
                    .Build();
                
                _producerInitialized = true;
                _logger.LogInformation("Kafka producer created and ready");
            }
            return _producer!;
        }
    }

    public async Task PublishUserChangeEventAsync(UserChangeEvent userEvent)
    {
        // Check if Kafka is enabled in the sync strategy
        if (!await IsKafkaEnabledAsync())
        {
            _logger.LogDebug("Kafka publishing skipped - not enabled in sync strategy");

            // Log skipped event to sync history
            await LogSyncHistoryAsync(
                syncType: "KafkaPublishSkipped",
                description: $"Kafka not in sync strategy - {userEvent.EventType}",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Skipped"
            );

            return;
        }

        // Determine the target topic based on enrichment configuration
        var targetTopic = await GetTargetTopicAsync(userEvent.EntityType);

        try
        {
            var message = new Message<string, string>
            {
                Key = userEvent.UserId.ToString(),
                Value = JsonSerializer.Serialize(userEvent)
            };

            var producer = GetOrCreateProducer(); // Lazy init - only creates when actually publishing
            var result = await producer.ProduceAsync(targetTopic, message);
            _logger.LogInformation($"User change event published: {userEvent.EventType} for User {userEvent.UserId} to topic '{targetTopic}' at offset {result.Offset}");

            lock (_lock)
            {
                LastSuccessfulPublish = DateTime.UtcNow;
            }

            // Log successful publish to sync history
            await LogSyncHistoryAsync(
                syncType: $"Kafka{userEvent.EventType}",
                description: $"Published to Kafka topic '{targetTopic}' at offset {result.Offset}",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Success"
            );
        }
        catch (ProduceException<string, string> ex)
        {
            _logger.LogError(ex, $"Failed to publish user change event for User {userEvent.UserId}");
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }

            // Log failed publish to sync history
            await LogSyncHistoryAsync(
                syncType: $"Kafka{userEvent.EventType}",
                description: $"Failed to publish to Kafka",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Failed",
                errorMessage: ex.Message
            );

            // In production, you might want to implement retry logic or dead letter queue
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while publishing to Kafka");
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }

            // Log unexpected error to sync history
            await LogSyncHistoryAsync(
                syncType: $"Kafka{userEvent.EventType}",
                description: $"Unexpected error while publishing",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Failed",
                errorMessage: ex.Message
            );
        }
    }

    /// <summary>
    /// Determines the target Kafka topic based on enrichment configuration.
    /// If enrichment is enabled, routes to raw topic; otherwise, routes to final topic.
    /// </summary>
    private async Task<string> GetTargetTopicAsync(string entityType)
    {
        try
        {
            // Get enrichment configuration from transformation settings
            var enrichmentConfig = _configuration.GetSection($"Transformation:EntityTypes:{entityType}:KafkaEnrichment");

            if (enrichmentConfig.Exists())
            {
                var enrichmentEnabled = enrichmentConfig.GetValue<bool>("Enabled");

                if (enrichmentEnabled)
                {
                    var rawTopic = enrichmentConfig.GetValue<string>("RawTopic");
                    if (!string.IsNullOrEmpty(rawTopic))
                    {
                        _logger.LogDebug($"Kafka enrichment enabled for {entityType}. Routing to raw topic: {rawTopic}");
                        return rawTopic;
                    }
                }
            }

            // Fall back to default topic if enrichment not configured or disabled
            _logger.LogDebug($"Kafka enrichment disabled or not configured for {entityType}. Using default topic: {_topic}");
            return _topic;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, $"Error checking enrichment configuration for {entityType}. Using default topic.");
            return _topic;
        }
    }

    private async Task<bool> IsKafkaEnabledAsync()
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var configService = scope.ServiceProvider.GetRequiredService<IConfigService>();
            
            // Check database configuration first
            var syncStrategy = await configService.GetValueAsync("Sync.Strategy");
            
            if (string.IsNullOrEmpty(syncStrategy))
            {
                // Fallback: Kafka is enabled by default if not configured
                return true;
            }

            var kafkaEnabled = syncStrategy.Equals("Kafka", StringComparison.OrdinalIgnoreCase) ||
                              syncStrategy.Equals("All", StringComparison.OrdinalIgnoreCase) ||
                              syncStrategy.Equals("Fallback", StringComparison.OrdinalIgnoreCase);

            return kafkaEnabled;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error checking Kafka configuration. Defaulting to enabled.");
            return true; // Default to enabled if we can't check
        }
    }

    private async Task LogSyncHistoryAsync(
        string syncType,
        string? description = null,
        int? userId = null,
        string? userName = null,
        string status = "Success",
        string? errorMessage = null)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var syncHistoryService = scope.ServiceProvider.GetRequiredService<ISyncHistoryService>();
            
            await syncHistoryService.LogSyncAsync(
                syncType: syncType,
                description: description,
                userId: userId,
                userName: userName,
                recordsAffected: 1,
                status: status,
                errorMessage: errorMessage
            );
        }
        catch (Exception ex)
        {
            // Don't throw - sync history logging shouldn't break the main operation
            _logger.LogWarning(ex, "Failed to log sync history");
        }
    }

    public void Dispose()
    {
        _producer?.Flush(TimeSpan.FromSeconds(10));
        _producer?.Dispose();
    }
}
