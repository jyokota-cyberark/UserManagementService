using System.Text.Json;
using UserManagementService.Models;
using UserManagementService.Services.SchemaRegistry;

namespace UserManagementService.Services;

public interface ISchemaFieldValidator
{
    Task<SchemaValidationResult> ValidateFieldMappingsAsync(
        string targetSchemaSubject,
        List<FieldMapping> mappings);
    
    Task<List<string>> GetExistingFieldsAsync(string targetSchemaSubject);
    
    Task<bool> FieldExistsInSchemaAsync(string targetSchemaSubject, string fieldName);
}

public class SchemaFieldValidator : ISchemaFieldValidator
{
    private readonly ISchemaRegistryService _schemaRegistry;
    private readonly ILogger<SchemaFieldValidator> _logger;
    
    public SchemaFieldValidator(
        ISchemaRegistryService schemaRegistry,
        ILogger<SchemaFieldValidator> logger)
    {
        _schemaRegistry = schemaRegistry;
        _logger = logger;
    }
    
    public async Task<SchemaValidationResult> ValidateFieldMappingsAsync(
        string targetSchemaSubject,
        List<FieldMapping> mappings)
    {
        var result = new SchemaValidationResult
        {
            TargetSchemaSubject = targetSchemaSubject,
            IsValid = true,
            MissingFields = new List<MissingFieldInfo>(),
            ExistingFields = new List<string>()
        };
        
        try
        {
            // Get current schema from registry
            var schema = await _schemaRegistry.GetSchemaAsync(targetSchemaSubject);
            if (schema == null || string.IsNullOrEmpty(schema.SchemaString))
            {
                result.IsValid = false;
                result.ErrorMessage = $"Schema '{targetSchemaSubject}' not found in registry";
                return result;
            }
            
            // Parse Avro schema to get field names
            var existingFields = await GetExistingFieldsAsync(targetSchemaSubject);
            result.ExistingFields = existingFields;
            
            // Check each mapping's target field
            foreach (var mapping in mappings)
            {
                var fieldExists = existingFields.Any(f => 
                    f.Equals(mapping.TargetFieldName, StringComparison.OrdinalIgnoreCase));
                
                if (!fieldExists)
                {
                    result.MissingFields.Add(new MissingFieldInfo
                    {
                        FieldName = mapping.TargetFieldName,
                        MappingId = mapping.Id,
                        MappingType = mapping.MappingType ?? "unknown",
                        SourceFieldName = mapping.SourceFieldName,
                        SuggestedType = InferAvroType(mapping)
                    });
                }
            }
            
            result.IsValid = result.MissingFields.Count == 0;
            
            _logger.LogInformation(
                "Validated {MappingCount} mappings for schema {Schema}: {MissingCount} missing fields",
                mappings.Count, targetSchemaSubject, result.MissingFields.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating field mappings for schema {Schema}", targetSchemaSubject);
            result.IsValid = false;
            result.ErrorMessage = ex.Message;
        }
        
        return result;
    }
    
    public async Task<List<string>> GetExistingFieldsAsync(string targetSchemaSubject)
    {
        try
        {
            var schema = await _schemaRegistry.GetSchemaAsync(targetSchemaSubject);
            if (schema == null || string.IsNullOrEmpty(schema.SchemaString))
            {
                return new List<string>();
            }
            
            // Parse Avro schema JSON to extract field names
            var avroSchema = JsonSerializer.Deserialize<AvroSchemaDefinition>(schema.SchemaString);
            return avroSchema?.Fields?.Select(f => f.Name).ToList() ?? new List<string>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting existing fields for schema {Schema}", targetSchemaSubject);
            return new List<string>();
        }
    }
    
    public async Task<bool> FieldExistsInSchemaAsync(string targetSchemaSubject, string fieldName)
    {
        var existingFields = await GetExistingFieldsAsync(targetSchemaSubject);
        return existingFields.Any(f => 
            f.Equals(fieldName, StringComparison.OrdinalIgnoreCase));
    }
    
    private string InferAvroType(FieldMapping mapping)
    {
        // Infer Avro type based on mapping type and source
        return mapping.MappingType?.ToLower() switch
        {
            "calculated" => "string",  // Default for calculated fields
            "direct" => InferFromSourceField(mapping.SourceFieldName),
            _ => "string"
        };
    }
    
    private string InferFromSourceField(string? sourceFieldName)
    {
        if (string.IsNullOrEmpty(sourceFieldName))
            return "string";
        
        // Simple heuristics - can be enhanced
        if (sourceFieldName.Contains("id", StringComparison.OrdinalIgnoreCase))
            return "int";
        if (sourceFieldName.Contains("date", StringComparison.OrdinalIgnoreCase) ||
            sourceFieldName.Contains("time", StringComparison.OrdinalIgnoreCase))
            return "long";  // Timestamp
        if (sourceFieldName.Contains("active", StringComparison.OrdinalIgnoreCase) ||
            sourceFieldName.Contains("enabled", StringComparison.OrdinalIgnoreCase))
            return "boolean";
        
        return "string";  // Default
    }
}

public class SchemaValidationResult
{
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public bool IsValid { get; set; }
    public string? ErrorMessage { get; set; }
    public List<string> ExistingFields { get; set; } = new();
    public List<MissingFieldInfo> MissingFields { get; set; } = new();
}

public class MissingFieldInfo
{
    public string FieldName { get; set; } = string.Empty;
    public int MappingId { get; set; }
    public string MappingType { get; set; } = string.Empty;
    public string? SourceFieldName { get; set; }
    public string SuggestedType { get; set; } = "string";
}

public class AvroSchemaDefinition
{
    public string Type { get; set; } = "record";
    public string Name { get; set; } = string.Empty;
    public string? Namespace { get; set; }
    public List<AvroFieldDefinition>? Fields { get; set; }
}

public class AvroFieldDefinition
{
    public string Name { get; set; } = string.Empty;
    public object Type { get; set; } = "string";  // Can be string or complex object
    public object? Default { get; set; }
    public string? Doc { get; set; }
}
