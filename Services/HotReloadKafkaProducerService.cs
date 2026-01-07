using Confluent.Kafka;
using System.Text.Json;
using UserManagementService.Models;
using UserManagementService.Services.Serialization;
using EntityContracts.Serialization;

namespace UserManagementService.Services;

/// <summary>
/// Kafka Producer Service with hot reload support.
/// Recreates producer when bootstrap servers or topic configuration changes.
/// Supports multiple serialization formats: JSON and Avro.
/// </summary>
public class HotReloadKafkaProducerService : IKafkaProducerService, IDisposable
{
    private IProducer<string, byte[]>? _producer;
    private string _bootstrapServers;
    private string _topic;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly ILogger<HotReloadKafkaProducerService> _logger;
    private readonly object _lock = new object();
    private bool _disposed;
    private IMessageSerializer<UserChangeEvent>? _serializer;

    public bool IsKafkaConfigured { get; private set; } = true;
    public DateTime? LastSuccessfulPublish { get; private set; }
    public DateTime? LastFailedPublish { get; private set; }

    public HotReloadKafkaProducerService(
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        ILogger<HotReloadKafkaProducerService> logger)
    {
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _logger = logger;
        
        // Initialize from current configuration
        _bootstrapServers = string.Empty;
        _topic = string.Empty;
        
        // Subscribe to configuration changes and initial load will happen async
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var configService = scope.ServiceProvider.GetRequiredService<IConfigService>();
        
        // Subscribe to configuration changes
        configService.ConfigurationChanged += OnConfigurationChanged;
        
        _bootstrapServers = await configService.GetValueAsync("Kafka.BootstrapServers") ?? "localhost:9092";
        _topic = await configService.GetValueAsync("Kafka.Topic") ?? "user-changes";
        
        lock (_lock)
        {
            RecreateProducer();
        }
    }

    private void OnConfigurationChanged(object? sender, ConfigurationChangedEventArgs e)
    {
        // Only reload for Kafka configuration changes (not topics/groups)
        if (e.Key == "Kafka.BootstrapServers" || e.Key == "Kafka.Topic")
        {
            _logger.LogInformation("Kafka configuration changed: {Key}. Recreating producer...", e.Key);
            
            lock (_lock)
            {
                if (e.Key == "Kafka.BootstrapServers")
                {
                    _bootstrapServers = e.NewValue;
                }
                else if (e.Key == "Kafka.Topic")
                {
                    _topic = e.NewValue;
                }
                
                RecreateProducer();
            }
            
            _logger.LogInformation("Kafka producer recreated with new configuration");
        }
    }

    private void RecreateProducer()
    {
        // Dispose old producer
        if (_producer != null)
        {
            try
            {
                _producer.Flush(TimeSpan.FromSeconds(5));
                _producer.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error disposing old Kafka producer");
            }
        }

        // Create new producer
        var config = new ProducerConfig
        {
            BootstrapServers = _bootstrapServers,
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
            
        _logger.LogInformation("Kafka producer initialized with servers: {Servers}, topic: {Topic}", 
            _bootstrapServers, _topic);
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
            return;
        }

        IProducer<string, byte[]>? producer;
        string topic;
        
        lock (_lock)
        {
            if (_producer == null)
            {
                _logger.LogWarning("Kafka producer not initialized yet, skipping event publication");
                return;
            }
            producer = _producer;
            topic = _topic;
        }

        try
        {
            // Get or create serializer respecting configured format
            var serializer = GetOrCreateSerializer();
            
            // Serialize the event using configured format (JSON or Avro)
            var valueBytes = await serializer.SerializeAsync(userEvent, $"{topic}-value");
            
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

            var result = await producer.ProduceAsync(topic, message);
            _logger.LogInformation("✅ User change event published: {EventType} for User {UserId} at offset {Offset} ({Format}, {Bytes} bytes)",
                userEvent.EventType, userEvent.UserId, result.Offset, serializer.Format, valueBytes.Length);
            
            LastSuccessfulPublish = DateTime.UtcNow;
        }
        catch (ProduceException<string, byte[]> ex)
        {
            _logger.LogError(ex, "Failed to publish user change event for User {UserId}", userEvent.UserId);
            LastFailedPublish = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while publishing to Kafka");
            LastFailedPublish = DateTime.UtcNow;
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

    public void Dispose()
    {
        if (_disposed) return;
        
        _disposed = true;
        
        // Note: ConfigService event handler will be garbage collected when this instance is disposed
        
        lock (_lock)
        {
            if (_producer != null)
            {
                try
                {
                    _producer.Flush(TimeSpan.FromSeconds(10));
                    _producer.Dispose();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error disposing Kafka producer");
                }
            }
        }
    }
}
