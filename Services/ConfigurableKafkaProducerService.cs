using Confluent.Kafka;
using UserManagementService.Models;
using UserManagementService.Services.Serialization;
using EntityContracts;
using EntityContracts.Serialization;

namespace UserManagementService.Services;

public interface IConfigurableKafkaProducerService
{
    Task PublishUserChangeEventAsync(UserChangeEvent userEvent);
    Task PublishRoleChangeEventAsync(RoleChangeEvent roleEvent);
    Task PublishRoleMemberChangeEventAsync(RoleMemberChangeEvent changeEvent);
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
                    var factory = _serviceProvider.GetRequiredService<MessageSerializerFactory>();
                    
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

    public async Task PublishUserChangeEventAsync(UserChangeEvent userEvent)
    {
        // Check if Kafka is enabled in the sync strategy
        if (!await IsKafkaEnabledAsync())
        {
            _logger.LogDebug("Kafka publishing skipped - not enabled in sync strategy");
            
            await LogSyncHistoryAsync(
                syncType: $"Kafka{userEvent.EventType}",
                description: "Skipped - Kafka not enabled in sync strategy",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Skipped"
            );
            
            return;
        }

        try
        {
            // Get or create serializer
            var serializer = GetOrCreateSerializer();
            
            // Serialize the event using configured format
            var valueBytes = await serializer.SerializeAsync(userEvent, $"{_topic}-value");
            
            var message = new Message<string, byte[]>
            {
                Key = userEvent.UserId.ToString(),
                Value = valueBytes,
                Headers = new Headers
                {
                    { "content-type", System.Text.Encoding.UTF8.GetBytes(serializer.ContentType) },
                    { "serialization-format", System.Text.Encoding.UTF8.GetBytes(serializer.Format) }
                }
            };

            var producer = GetOrCreateProducer();
            var result = await producer.ProduceAsync(_topic, message);
            
            _logger.LogInformation(
                "✅ User change event published: {EventType} for User {UserId} at offset {Offset} ({Format}, {Bytes} bytes)",
                userEvent.EventType, userEvent.UserId, result.Offset, serializer.Format, valueBytes.Length);
            
            lock (_lock)
            {
                LastSuccessfulPublish = DateTime.UtcNow;
            }
            
            await LogSyncHistoryAsync(
                syncType: $"Kafka{userEvent.EventType}",
                description: $"Published to Kafka at offset {result.Offset} using {serializer.Format}",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Success"
            );
        }
        catch (ProduceException<string, byte[]> ex)
        {
            _logger.LogError(ex, "❌ Failed to publish user change event for User {UserId}", userEvent.UserId);
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
            
            await LogSyncHistoryAsync(
                syncType: $"Kafka{userEvent.EventType}",
                description: $"Failed to publish to Kafka",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Failed",
                errorMessage: ex.Message
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Unexpected error while publishing to Kafka");
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
            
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
            // Serialize event to JSON
            var jsonSerializer = _serviceProvider.GetRequiredService<IMessageSerializer<DynamicEntityEvent>>();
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

    public async Task PublishRoleChangeEventAsync(RoleChangeEvent roleEvent)
    {
        // Check if Kafka is enabled in the sync strategy
        if (!await IsKafkaEnabledAsync())
        {
            _logger.LogDebug("Kafka publishing skipped - not enabled in sync strategy");
            return;
        }

        try
        {
            var topic = _configuration["Kafka:RoleTopic"] ?? "role-changes";
            var serializationFormat = _configuration["Kafka:Serialization:Format"] ?? "json";

            // Create appropriate serializer for RoleChangeEvent
            IMessageSerializer<RoleChangeEvent>? roleSerializer = null;
            if (serializationFormat.Equals("json", StringComparison.OrdinalIgnoreCase))
            {
                roleSerializer = new JsonMessageSerializer<RoleChangeEvent>(_serviceProvider.GetRequiredService<ILogger<JsonMessageSerializer<RoleChangeEvent>>>());
            }
            else
            {
                roleSerializer = new JsonMessageSerializer<RoleChangeEvent>(_serviceProvider.GetRequiredService<ILogger<JsonMessageSerializer<RoleChangeEvent>>>());
            }

            // Serialize the event
            var valueBytes = await roleSerializer.SerializeAsync(roleEvent, $"{topic}-value");

            var message = new Message<string, byte[]>
            {
                Key = roleEvent.RoleId.ToString(),
                Value = valueBytes,
                Headers = new Headers
                {
                    { "content-type", System.Text.Encoding.UTF8.GetBytes(roleSerializer.ContentType) },
                    { "serialization-format", System.Text.Encoding.UTF8.GetBytes(roleSerializer.Format) }
                }
            };

            var producer = GetOrCreateProducer();
            var result = await producer.ProduceAsync(topic, message);

            _logger.LogInformation(
                "✅ Role change event published: {EventType} for Role {RoleId} at offset {Offset} ({Format}, {Bytes} bytes)",
                roleEvent.EventType, roleEvent.RoleId, result.Offset, roleSerializer.Format, valueBytes.Length);

            lock (_lock)
            {
                LastSuccessfulPublish = DateTime.UtcNow;
            }
        }
        catch (ProduceException<string, byte[]> ex)
        {
            _logger.LogError(ex, "❌ Failed to publish role change event for Role {RoleId}", roleEvent.RoleId);
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Unexpected error while publishing role change event");
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
        }
    }

    public async Task PublishRoleMemberChangeEventAsync(RoleMemberChangeEvent changeEvent)
    {
        var topic = _configuration["Kafka:RoleMemberTopic"] ?? "role-member-changes";
        
        try
        {
            var memberSerializer = _serviceProvider.GetRequiredService<IMessageSerializer<RoleMemberChangeEvent>>();
            var valueBytes = await memberSerializer.SerializeAsync(changeEvent, topic);

            var message = new Message<string, byte[]>
            {
                Key = changeEvent.RoleId.ToString(),
                Value = valueBytes,
                Headers = new Headers
                {
                    { "content-type", System.Text.Encoding.UTF8.GetBytes(memberSerializer.ContentType) },
                    { "serialization-format", System.Text.Encoding.UTF8.GetBytes(memberSerializer.Format) }
                }
            };

            var producer = GetOrCreateProducer();
            var result = await producer.ProduceAsync(topic, message);

            _logger.LogInformation(
                "✅ RoleMember change event published: {Operation} for Role {RoleId}, User {UserId} at offset {Offset} ({Format}, {Bytes} bytes)",
                changeEvent.Operation, changeEvent.RoleId, changeEvent.UserId, result.Offset, memberSerializer.Format, valueBytes.Length);

            lock (_lock)
            {
                LastSuccessfulPublish = DateTime.UtcNow;
            }
        }
        catch (ProduceException<string, byte[]> ex)
        {
            _logger.LogError(ex, "❌ Failed to publish RoleMember change event for Role {RoleId}, User {UserId}", 
                changeEvent.RoleId, changeEvent.UserId);
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Unexpected error while publishing RoleMember change event");
            lock (_lock)
            {
                LastFailedPublish = DateTime.UtcNow;
            }
            throw;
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
