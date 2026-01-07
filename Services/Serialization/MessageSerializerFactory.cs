using EntityContracts.Serialization;

namespace UserManagementService.Services.Serialization;

/// <summary>
/// Serialization configuration
/// </summary>
public class SerializationConfig
{
    public string Format { get; set; } = "json";
    public bool UseSchemaRegistry { get; set; } = false;
    public string? SchemaRegistryUrl { get; set; }
}

/// <summary>
/// Factory for creating message serializers based on configuration
/// </summary>
public class MessageSerializerFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<MessageSerializerFactory> _logger;

    public MessageSerializerFactory(
        IServiceProvider serviceProvider,
        ILogger<MessageSerializerFactory> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public IMessageSerializer<T> Create<T>(SerializationConfig config)
    {
        var format = config.Format?.ToLowerInvariant() ?? "json";

        _logger.LogInformation(
            "Creating message serializer: Format={Format}, UseSchemaRegistry={UseRegistry}",
            format, config.UseSchemaRegistry);

        return format switch
        {
            "json" => CreateJsonSerializer<T>(),
            "avro" => CreateAvroSerializer<T>(config),
            _ => throw new NotSupportedException($"Serialization format '{format}' is not supported")
        };
    }

    private IMessageSerializer<T> CreateJsonSerializer<T>()
    {
        var logger = _serviceProvider.GetRequiredService<ILogger<JsonMessageSerializer<T>>>();
        return new JsonMessageSerializer<T>(logger);
    }

    private IMessageSerializer<T> CreateAvroSerializer<T>(SerializationConfig config)
    {
        var logger = _serviceProvider.GetRequiredService<ILogger<AvroMessageSerializer<T>>>();
        var avroConverter = _serviceProvider.GetRequiredService<IAvroConverter>();
        
        ISchemaRegistryAdapter? schemaRegistry = null;
        if (config.UseSchemaRegistry)
        {
            schemaRegistry = _serviceProvider.GetService<ISchemaRegistryAdapter>();
            if (schemaRegistry == null)
            {
                _logger.LogWarning("Schema Registry requested but ISchemaRegistryAdapter not registered - continuing without it");
            }
        }
        
        return new AvroMessageSerializer<T>(
            logger,
            avroConverter,
            schemaRegistry,
            config.UseSchemaRegistry);
    }
}
