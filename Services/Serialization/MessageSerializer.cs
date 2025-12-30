using System.Text;
using System.Text.Json;

namespace UserManagementService.Services.Serialization;

/// <summary>
/// Abstraction for message serialization/deserialization
/// </summary>
public interface IMessageSerializer<T>
{
    Task<byte[]> SerializeAsync(T data, string? subject = null);
    Task<T?> DeserializeAsync(byte[] data, string? subject = null);
    string ContentType { get; }
    string Format { get; }
}

/// <summary>
/// JSON message serializer
/// </summary>
public class JsonMessageSerializer<T> : IMessageSerializer<T>
{
    private readonly ILogger<JsonMessageSerializer<T>> _logger;
    private readonly JsonSerializerOptions _options;

    public string ContentType => "application/json";
    public string Format => "json";

    public JsonMessageSerializer(ILogger<JsonMessageSerializer<T>> logger)
    {
        _logger = logger;
        _options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };
    }

    public Task<byte[]> SerializeAsync(T data, string? subject = null)
    {
        try
        {
            var json = JsonSerializer.Serialize(data, _options);
            var bytes = Encoding.UTF8.GetBytes(json);
            _logger.LogDebug("Serialized {Type} to JSON ({Bytes} bytes)", typeof(T).Name, bytes.Length);
            return Task.FromResult(bytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to serialize {Type} to JSON", typeof(T).Name);
            throw;
        }
    }

    public Task<T?> DeserializeAsync(byte[] data, string? subject = null)
    {
        try
        {
            var json = Encoding.UTF8.GetString(data);
            var obj = JsonSerializer.Deserialize<T>(json, _options);
            _logger.LogDebug("Deserialized {Bytes} bytes to {Type}", data.Length, typeof(T).Name);
            return Task.FromResult(obj);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to deserialize JSON to {Type}", typeof(T).Name);
            throw;
        }
    }
}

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
/// Factory for creating serializers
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
        var avroConverter = _serviceProvider.GetRequiredService<ReflectionAvroConverter>();
        
        return new AvroMessageSerializer<T>(
            logger,
            avroConverter,
            config.UseSchemaRegistry);
    }
}
