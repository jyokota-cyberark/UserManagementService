using UserManagementService.Services.SchemaRegistry;
using UserManagementService.Services;
using Microsoft.AspNetCore.Mvc;

namespace UserManagementService.Controllers;

/// <summary>
/// Diagnostic endpoints for Schema Registry connectivity and management.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class SchemaRegistryController : ControllerBase
{
    private readonly ISchemaRegistryService _schemaRegistryService;
    private readonly IEntitySchemaBuilder _schemaBuilder;
    private readonly ILogger<SchemaRegistryController> _logger;

    public SchemaRegistryController(
        ISchemaRegistryService schemaRegistryService,
        IEntitySchemaBuilder schemaBuilder,
        ILogger<SchemaRegistryController> logger)
    {
        _schemaRegistryService = schemaRegistryService;
        _schemaBuilder = schemaBuilder;
        _logger = logger;
    }

    /// <summary>
    /// Check if Schema Registry is available and responding.
    /// </summary>
    [HttpGet("health")]
    public async Task<IActionResult> GetHealth()
    {
        try
        {
            var isAvailable = await _schemaRegistryService.IsAvailableAsync();
            if (isAvailable)
            {
                return Ok(new { status = "healthy", message = "Schema Registry is available" });
            }
            return StatusCode(503, new { status = "unhealthy", message = "Schema Registry is not responding" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking Schema Registry health");
            return StatusCode(500, new { status = "error", message = ex.Message });
        }
    }

    /// <summary>
    /// Get all registered subjects in the Schema Registry.
    /// </summary>
    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects()
    {
        try
        {
            var subjects = await _schemaRegistryService.GetSubjectsAsync();
            return Ok(new { subjects, count = subjects.Count });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving subjects from Schema Registry");
            return StatusCode(500, new { status = "error", message = ex.Message });
        }
    }

    /// <summary>
    /// Get the schema for a specific entity type.
    /// </summary>
    [HttpGet("schema/{entityType}")]
    public async Task<IActionResult> GetSchema(string entityType)
    {
        try
        {
            var schema = await _schemaRegistryService.GetSchemaAsync(entityType);
            if (schema is null)
            {
                return NotFound(new { message = $"No schema found for entity type '{entityType}'" });
            }

            return Ok(new
            {
                entityType,
                schemaString = schema.SchemaString
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema for entity type {EntityType}", entityType);
            return StatusCode(500, new { status = "error", message = ex.Message });
        }
    }

    /// <summary>
    /// Get parsed field information for a Kafka Schema Registry subject.
    /// Returns local schema with warning if Schema Registry is unreachable.
    /// </summary>
    [HttpGet("fields/{**subject}")]
    public async Task<IActionResult> GetSchemaFields(string subject)
    {
        try
        {
            var decodedSubject = Uri.UnescapeDataString(subject);
            _logger.LogInformation("Fetching schema for subject: {Subject}", decodedSubject);
            
            var schema = await _schemaRegistryService.GetSchemaBySubjectAsync(decodedSubject);

            if (schema is not null)
            {
                _logger.LogInformation("Schema retrieved from registry, SchemaString length: {Length}", schema.SchemaString?.Length ?? 0);
                _logger.LogDebug("Schema content: {SchemaString}", schema.SchemaString);

                // Parse Avro schema to extract fields
                var fields = ParseAvroSchemaFields(schema.SchemaString);

                _logger.LogInformation("Parsed {Count} fields from schema", fields.Count);
                return Ok(new
                {
                    fields,
                    source = "schema-registry",
                    subject = decodedSubject
                });
            }

            // Schema Registry unavailable - return local schema with warning
            _logger.LogWarning("Schema Registry unreachable or subject '{Subject}' not found", decodedSubject);
            
            // Infer entity type from subject name
            var entityType = InferEntityTypeFromSubject(decodedSubject);
            
            if (!string.IsNullOrEmpty(entityType))
            {
                _logger.LogInformation("Returning local schema for entity type '{EntityType}'", entityType);
                var entityFields = _schemaBuilder.GetSchemaForEntity(entityType);
                
                if (entityFields.Any())
                {
                    return Ok(new
                    {
                        fields = entityFields,
                        source = "local-schema",
                        subject = decodedSubject,
                        warning = "Schema Registry is unreachable. Showing local entity schema instead.",
                        entityType
                    });
                }
            }

            _logger.LogWarning("No schema found for subject '{Subject}' and could not infer entity type", decodedSubject);
            return NotFound(new { message = $"No schema found for subject '{decodedSubject}' and unable to infer entity type" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema fields for subject {Subject}", subject);
            return StatusCode(500, new { status = "error", message = ex.Message });
        }
    }

    /// <summary>
    /// Infer entity type from schema registry subject name.
    /// Handles patterns like "user-value", "role-value", "User", etc.
    /// </summary>
    private string? InferEntityTypeFromSubject(string subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
            return null;

        // Remove common suffixes
        var normalized = subject
            .Replace("-value", "", StringComparison.OrdinalIgnoreCase)
            .Replace("-key", "", StringComparison.OrdinalIgnoreCase)
            .Replace("_value", "", StringComparison.OrdinalIgnoreCase)
            .Replace("_key", "", StringComparison.OrdinalIgnoreCase);

        // Capitalize first letter to match entity type convention
        if (normalized.Length > 0)
        {
            normalized = char.ToUpper(normalized[0]) + normalized.Substring(1).ToLower();
        }

        // Verify this entity type exists
        var availableTypes = _schemaBuilder.GetAvailableEntityTypes();
        var matchingType = availableTypes.FirstOrDefault(t => 
            t.Value.Equals(normalized, StringComparison.OrdinalIgnoreCase));

        return matchingType?.Value;
    }

    private List<SchemaFieldInfo> ParseAvroSchemaFields(string? avroSchemaJson)
    {
        try
        {
            if (string.IsNullOrEmpty(avroSchemaJson))
            {
                _logger.LogWarning("Avro schema JSON is null or empty");
                return new List<SchemaFieldInfo>();
            }

            _logger.LogDebug("Attempting to parse Avro schema JSON");
            var schemaDoc = System.Text.Json.JsonDocument.Parse(avroSchemaJson);
            var fields = new List<SchemaFieldInfo>();

            _logger.LogDebug("Root element kind: {Kind}", schemaDoc.RootElement.ValueKind);

            if (schemaDoc.RootElement.TryGetProperty("fields", out var fieldsArray))
            {
                _logger.LogInformation("Found 'fields' property, enumerating array");
                foreach (var field in fieldsArray.EnumerateArray())
                {
                    var fieldName = field.GetProperty("name").GetString() ?? "";
                    var fieldType = GetAvroFieldType(field.GetProperty("type"));

                    _logger.LogDebug("Adding field: {FieldName} ({FieldType})", fieldName, fieldType);

                    fields.Add(new SchemaFieldInfo
                    {
                        FieldName = fieldName,
                        DisplayName = fieldName,
                        FieldType = fieldType,
                        IsRequired = !IsNullableType(field.GetProperty("type")),
                        Description = field.TryGetProperty("doc", out var doc) ? doc.GetString() : null
                    });
                }
            }
            else
            {
                _logger.LogWarning("No 'fields' property found in schema root");
            }

            return fields;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error parsing Avro schema: {Message}", ex.Message);
            return new List<SchemaFieldInfo>();
        }
    }

    private string GetAvroFieldType(System.Text.Json.JsonElement typeElement)
    {
        if (typeElement.ValueKind == System.Text.Json.JsonValueKind.String)
        {
            return typeElement.GetString() ?? "string";
        }
        else if (typeElement.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            // Handle union types like ["null", "string"] or ["null", {"type": "enum", ...}]
            foreach (var item in typeElement.EnumerateArray())
            {
                if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var typeStr = item.GetString();
                    if (typeStr != "null")
                    {
                        return typeStr ?? "string";
                    }
                }
                else if (item.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    // Complex type like enum, record, map, etc.
                    if (item.TryGetProperty("type", out var complexType))
                    {
                        return complexType.GetString() ?? "object";
                    }
                    return "object";
                }
            }
        }
        else if (typeElement.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            // Complex type like {"type": "enum", ...} or {"type": "long", "logicalType": "timestamp-millis"}
            if (typeElement.TryGetProperty("type", out var typeProperty))
            {
                var typeName = typeProperty.GetString();
                // Check for logical type
                if (typeElement.TryGetProperty("logicalType", out var logicalType))
                {
                    return $"{typeName} ({logicalType.GetString()})";
                }
                return typeName ?? "object";
            }
            return "object";
        }
        return "string";
    }

    private bool IsNullableType(System.Text.Json.JsonElement typeElement)
    {
        if (typeElement.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var item in typeElement.EnumerateArray())
            {
                if (item.ValueKind == System.Text.Json.JsonValueKind.String && item.GetString() == "null")
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Register a new schema for an entity type.
    /// </summary>
    [HttpPost("register")]
    public async Task<IActionResult> RegisterSchema([FromBody] RegisterSchemaRequest request)
    {
        try
        {
            if (string.IsNullOrEmpty(request.Subject) || string.IsNullOrEmpty(request.SchemaJson))
            {
                return BadRequest(new { message = "Subject and SchemaJson are required" });
            }

            var schemaId = await _schemaRegistryService.RegisterSchemaAsync(request.Subject, request.SchemaJson);
            return Ok(new { subject = request.Subject, schemaId, message = "Schema registered successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error registering schema for subject {Subject}", request.Subject);
            return StatusCode(500, new { status = "error", message = ex.Message });
        }
    }
}

public class SchemaFieldInfo
{
    public string FieldName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string FieldType { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public int? MaxLength { get; set; }
    public string? Description { get; set; }
}

public class RegisterSchemaRequest
{
    public string? Subject { get; set; }
    public string? SchemaJson { get; set; }
}
