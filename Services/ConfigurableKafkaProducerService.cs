using Confluent.Kafka;
using UserManagementService.Models;
using UserManagementService.Services.Serialization;
using EntityContracts;
using EntityContracts.Serialization;

namespace UserManagementService.Services;

public interface IConfigurableKafkaProducerService
{
    Task PublishDynamicEventAsync(DynamicEntityEvent dynamicEvent);
    bool IsKafkaConfigured { get; }
    DateTime? LastSuccessfulPublish { get; }
    DateTime? LastFailedPublish { get; }
}

/// <summary>
/// Configurable Kafka Producer Service
/// Supports both JSON and Avro serialization based on configuration
/// </summary>
public class ConfigurableKafkaProducerService : IConfigurableKafkaProducerService, IDisposable
{
    private IProducer<string, byte[]>? _producer;
    private IMessageSerializer<UserChangeEvent>? _serializer;
    private readonly string _topic;
    private readonly ILogger<ConfigurableKafkaProducerService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly object _lock = new object();
    private bool _producerInitialized = false;

    public bool IsKafkaConfigured { get; private set; } = true;
    public DateTime? LastSuccessfulPublish { get; private set; }
    public DateTime? LastFailedPublish { get; private set; }

    public ConfigurableKafkaProducerService(
        IConfiguration configuration,
        ILogger<ConfigurableKafkaProducerService> logger,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _topic = configuration["Kafka:Topic"] ?? "user-changes";
        
        _logger.LogDebug("ConfigurableKafkaProducerService initialized (producer will be created on demand)");
    }

    private IProducer<string, byte[]> GetOrCreateProducer()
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

                _producer = new ProducerBuilder<string, byte[]>(config)
                    .SetErrorHandler((_, e) => _logger.LogError($"Kafka Error: {e.Reason}"))
                    .SetKeySerializer(Serializers.Utf8)  // Key is string, so UTF8
                    .SetValueSerializer(Serializers.ByteArray)  // Value is already byte[], pass-through
                    .Build();
                
                _producerInitialized = true;
                _logger.LogInformation("Kafka producer created and ready");
            }
            return _producer!;
        }
    }

    private IMessageSerializer<UserChangeEvent> GetOrCreateSerializer()
    {
        if (_serializer == null)
        {
            lock (_lock)
            {
                if (_serializer == null)
                {
                    // Create a scope to resolve scoped services
                    using var scope = _serviceProvider.CreateScope();
                    var factory = scope.ServiceProvider.GetRequiredService<MessageSerializerFactory>();
                    
                    var serializationConfig = new SerializationConfig
                    {
                        Format = _configuration["Kafka:Serialization:Format"] ?? "json",
                        UseSchemaRegistry = bool.Parse(_configuration["Kafka:Serialization:UseSchemaRegistry"] ?? "false"),
                        SchemaRegistryUrl = _configuration["SchemaRegistry:Url"]
                    };

                    _serializer = factory.Create<UserChangeEvent>(serializationConfig);
                    
                    _logger.LogInformation("🎯 Kafka producer using {Format} serialization", _serializer.Format);
                }
            }
        }
        return _serializer;
    }

    private async Task<bool> IsKafkaEnabledAsync()
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var configService = scope.ServiceProvider.GetRequiredService<IConfigService>();
            var syncStrategy = await configService.GetValueAsync("Sync.Strategy");
            
            if (string.IsNullOrEmpty(syncStrategy))
            {
                syncStrategy = _configuration["Sync:Strategy"] ?? _configuration["SyncStrategy"];
            }
            
            return !string.IsNullOrEmpty(syncStrategy) && 
                   syncStrategy.Contains("Kafka", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking Kafka configuration");
            return false;
        }
    }

    private async Task LogSyncHistoryAsync(
        string syncType,
        string description,
        int userId,
        string userName,
        string status,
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
                status: status,
                errorMessage: errorMessage
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log sync history");
        }
    }
    
    public async Task PublishDynamicEventAsync(DynamicEntityEvent dynamicEvent)
    {
        // Check if Kafka is enabled in the sync strategy
        if (!await IsKafkaEnabledAsync())
        {
            _logger.LogDebug("Kafka publishing skipped - not enabled in sync strategy");
            return;
        }
        
        var producer = GetOrCreateProducer();

        try
        {
            // Serialize event to JSON using a scope
            IMessageSerializer<DynamicEntityEvent> jsonSerializer;
            using (var scope = _serviceProvider.CreateScope())
            {
                jsonSerializer = scope.ServiceProvider.GetRequiredService<IMessageSerializer<DynamicEntityEvent>>();
            }
            var valueBytes = await jsonSerializer.SerializeAsync(dynamicEvent);

            _logger.LogDebug(
                "Serialized dynamic event using {Format}: {Bytes} bytes",
                jsonSerializer.Format, valueBytes.Length);

            // Publish to Kafka
            var message = new Message<string, byte[]>
            {
                Key = $"{dynamicEvent.EntityType}_{dynamicEvent.EntityId}",
                Value = valueBytes
            };

            var result = await producer.ProduceAsync(_topic, message);

            _logger.LogInformation(
                "✅ Published dynamic event: {EntityType}/{EventType} for entity {EntityId} at offset {Offset} using {Format} ({Bytes} bytes)",
                dynamicEvent.EntityType, dynamicEvent.EventType, dynamicEvent.EntityId, 
                result.Offset, jsonSerializer.Format, valueBytes.Length);

            lock (_lock)
            {
                LastSuccessfulPublish = DateTime.UtcNow;
            }
        }
        catch (ProduceException<string, byte[]> ex)
        {
            _logger.LogError(ex, 
                "❌ Failed to publish dynamic event for {EntityType} {EntityId}",
                dynamicEvent.EntityType, dynamicEvent.EntityId);
                
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Unexpected error while publishing dynamic event to Kafka");
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _producer?.Flush(TimeSpan.FromSeconds(10));
            _producer?.Dispose();
            _logger.LogInformation("Kafka producer disposed");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error disposing producer");
        }
    }
}
