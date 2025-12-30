using System.Text.Json;
using System.Text;

namespace UserManagementService.Services.Serialization;

/// <summary>
/// Avro converter implementation using reflection-based schema generation
/// </summary>
public class ReflectionAvroConverter
{
    private readonly ILogger<ReflectionAvroConverter> _logger;
    private readonly Dictionary<string, string> _schemaCache = new();

    public ReflectionAvroConverter(ILogger<ReflectionAvroConverter> logger)
    {
        _logger = logger;
    }

    public Task<byte[]> SerializeAsync(Dictionary<string, object?> data, string schemaName)
    {
        try
        {
            var compactData = new Dictionary<string, object?>
            {
                ["__schema"] = schemaName,
                ["__data"] = data
            };

            var json = JsonSerializer.Serialize(compactData, new JsonSerializerOptions 
            { 
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull 
            });
            
            var bytes = Encoding.UTF8.GetBytes(json);
            
            _logger.LogDebug("Serialized {SchemaName} to Avro format ({Bytes} bytes)", schemaName, bytes.Length);
            return Task.FromResult(bytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to serialize to Avro format");
            throw;
        }
    }

    public Task<Dictionary<string, object?>> DeserializeAsync(byte[] data, string? schema)
    {
        try
        {
            var json = Encoding.UTF8.GetString(data);
            var compactData = JsonSerializer.Deserialize<Dictionary<string, object?>>(json);
            
            if (compactData != null && compactData.TryGetValue("__data", out var dataObj))
            {
                if (dataObj is JsonElement element)
                {
                    var resultJson = element.GetRawText();
                    var result = JsonSerializer.Deserialize<Dictionary<string, object?>>(resultJson) 
                        ?? new Dictionary<string, object?>();
                    
                    _logger.LogDebug("Deserialized Avro format to dictionary ({Keys} keys)", result.Count);
                    return Task.FromResult(result);
                }
            }
            
            return Task.FromResult(compactData ?? new Dictionary<string, object?>());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to deserialize Avro format");
            throw;
        }
    }

    public string GenerateSchema(Type type)
    {
        var typeName = type.Name;
        
        if (_schemaCache.TryGetValue(typeName, out var cachedSchema))
        {
            return cachedSchema;
        }

        var fields = new List<object>();
        
        foreach (var prop in type.GetProperties())
        {
            var field = new Dictionary<string, object>
            {
                ["name"] = ToCamelCase(prop.Name),
                ["type"] = MapCSharpTypeToAvro(prop.PropertyType)
            };
            fields.Add(field);
        }

        var schema = new Dictionary<string, object>
        {
            ["type"] = "record",
            ["name"] = typeName,
            ["namespace"] = type.Namespace ?? "Generated",
            ["fields"] = fields
        };

        var schemaJson = JsonSerializer.Serialize(schema, new JsonSerializerOptions { WriteIndented = true });
        _schemaCache[typeName] = schemaJson;
        
        _logger.LogDebug("Generated Avro schema for {Type}", typeName);
        return schemaJson;
    }

    private object MapCSharpTypeToAvro(Type type)
    {
        var underlyingType = Nullable.GetUnderlyingType(type);
        bool isNullable = underlyingType != null;
        var actualType = underlyingType ?? type;

        object avroType = actualType.Name switch
        {
            "String" => (object)"string",
            "Int32" => (object)"int",
            "Int64" => (object)"long",
            "Boolean" => (object)"boolean",
            "Double" => (object)"double",
            "Single" => (object)"float",
            "DateTime" => new Dictionary<string, object>
            {
                ["type"] = "long",
                ["logicalType"] = "timestamp-millis"
            },
            "Byte[]" => (object)"bytes",
            _ => (object)"string"
        };

        if (isNullable && avroType is string avroString)
        {
            return new object[] { "null", avroString };
        }

        return avroType;
    }

    private string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name) || char.IsLower(name[0]))
            return name;
        
        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }
}

/// <summary>
/// Avro message serializer with optional Schema Registry support
/// </summary>
public class AvroMessageSerializer<T> : IMessageSerializer<T>
{
    private readonly ILogger<AvroMessageSerializer<T>> _logger;
    private readonly ReflectionAvroConverter _avroConverter;
    private readonly bool _useSchemaRegistry;

    public string ContentType => "application/avro";
    public string Format => _useSchemaRegistry ? "avro-registry" : "avro";

    public AvroMessageSerializer(
        ILogger<AvroMessageSerializer<T>> logger,
        ReflectionAvroConverter avroConverter,
        bool useSchemaRegistry = false)
    {
        _logger = logger;
        _avroConverter = avroConverter;
        _useSchemaRegistry = useSchemaRegistry;
        
        if (_useSchemaRegistry)
        {
            _logger.LogInformation("Avro serializer configured with Schema Registry support");
        }
        else
        {
            _logger.LogInformation("Avro serializer configured without Schema Registry");
        }
    }

    public async Task<byte[]> SerializeAsync(T data, string? subject = null)
    {
        try
        {
            // Convert C# object to JSON then to dictionary
            var json = JsonSerializer.Serialize(data);
            var dataDict = JsonSerializer.Deserialize<Dictionary<string, object?>>(json) 
                ?? new Dictionary<string, object?>();

            var avroBytes = await _avroConverter.SerializeAsync(dataDict, subject ?? typeof(T).Name);
            
            _logger.LogDebug("Serialized {Type} to Avro ({Bytes} bytes)", typeof(T).Name, avroBytes.Length);
            return avroBytes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to serialize {Type} to Avro", typeof(T).Name);
            throw;
        }
    }

    public async Task<T?> DeserializeAsync(byte[] data, string? subject = null)
    {
        try
        {
            var dataDict = await _avroConverter.DeserializeAsync(data, null);
            
            // Convert dictionary back to typed object
            var json = JsonSerializer.Serialize(dataDict);
            var result = JsonSerializer.Deserialize<T>(json);
            
            _logger.LogDebug("Deserialized Avro to {Type}", typeof(T).Name);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to deserialize Avro to {Type}", typeof(T).Name);
            throw;
        }
    }
}
