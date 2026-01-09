using System.Text.Json;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services.SchemaRegistry;

namespace UserManagementService.Services;

public interface ISchemaFieldManager
{
    Task<SchemaFieldOperationResult> AddFieldsToSchemaAsync(
        string targetSchemaSubject,
        List<NewFieldRequest> newFields,
        string modifiedBy);
    
    Task<SchemaFieldOperationResult> UpdateFieldInSchemaAsync(
        string targetSchemaSubject,
        string fieldName,
        UpdateFieldRequest request,
        string modifiedBy);
    
    Task<SchemaVersionInfo> GetCurrentSchemaVersionAsync(string targetSchemaSubject);
}

public class SchemaFieldManager : ISchemaFieldManager
{
    private readonly ISchemaRegistryService _schemaRegistry;
    private readonly ILogger<SchemaFieldManager> _logger;
    private readonly ApplicationDbContext _context;
    
    public SchemaFieldManager(
        ISchemaRegistryService schemaRegistry,
        ILogger<SchemaFieldManager> logger,
        ApplicationDbContext context)
    {
        _schemaRegistry = schemaRegistry;
        _logger = logger;
        _context = context;
    }
    
    public async Task<SchemaFieldOperationResult> AddFieldsToSchemaAsync(
        string targetSchemaSubject,
        List<NewFieldRequest> newFields,
        string modifiedBy)
    {
        var result = new SchemaFieldOperationResult
        {
            Success = false,
            TargetSchemaSubject = targetSchemaSubject
        };
        
        try
        {
            // 1. Get current schema with metadata
            var currentSchemaMetadata = await _schemaRegistry.GetLatestSchemaMetadataBySubjectAsync(targetSchemaSubject);
            if (currentSchemaMetadata == null || currentSchemaMetadata.Schema == null || 
                string.IsNullOrEmpty(currentSchemaMetadata.Schema.SchemaString))
            {
                result.ErrorMessage = $"Schema '{targetSchemaSubject}' not found";
                return result;
            }
            
            var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(
                currentSchemaMetadata.Schema.SchemaString,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (schema?.Fields == null)
            {
                result.ErrorMessage = "Invalid schema format";
                return result;
            }
            
            result.PreviousVersion = currentSchemaMetadata.Id.ToString();  // Store for rollback
            
            // 2. Add new fields with default values for compatibility
            foreach (var fieldRequest in newFields)
            {
                // Check if field already exists
                if (schema.Fields.Any(f => f.Name.Equals(fieldRequest.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    _logger.LogWarning("Field {Field} already exists in schema {Schema}", 
                        fieldRequest.Name, targetSchemaSubject);
                    continue;
                }
                
                // Create new field with default value for backward compatibility
                var newField = new AvroFieldDefinition
                {
                    Name = fieldRequest.Name,
                    Type = fieldRequest.IsRequired 
                        ? fieldRequest.Type 
                        : new object[] { "null", fieldRequest.Type },  // Union type for optional fields
                    Default = fieldRequest.DefaultValue ?? (fieldRequest.IsRequired ? null : "null"),
                    Doc = fieldRequest.Description
                };
                
                schema.Fields.Add(newField);
                result.AddedFields.Add(fieldRequest.Name);
                
                _logger.LogInformation(
                    "Added field {Field} ({Type}) to schema {Schema}",
                    fieldRequest.Name, fieldRequest.Type, targetSchemaSubject);
            }
            
            // 3. Register new schema version
            var newSchemaJson = JsonSerializer.Serialize(schema, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            _logger.LogDebug("Registering updated schema for {Subject}. Schema: {Schema}", 
                targetSchemaSubject, newSchemaJson);
            
            var newVersion = await _schemaRegistry.RegisterSchemaAsync(
                targetSchemaSubject, 
                newSchemaJson);
            
            result.NewVersion = newVersion.ToString();
            result.Success = true;
            
            // 4. Log schema change
            await LogSchemaChangeAsync(
                targetSchemaSubject,
                "ADD_FIELDS",
                result.AddedFields,
                modifiedBy,
                result.PreviousVersion,
                result.NewVersion);
            
            _logger.LogInformation(
                "Successfully added {Count} fields to schema {Schema}, new version: {Version}",
                result.AddedFields.Count, targetSchemaSubject, newVersion);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding fields to schema {Schema}", targetSchemaSubject);
            result.ErrorMessage = $"{ex.Message}{(ex.InnerException != null ? $" | Inner: {ex.InnerException.Message}" : "")}";
            
            // Log the full exception details for debugging
            _logger.LogError("Full exception details: {ExceptionType}: {Message}\nStack: {StackTrace}", 
                ex.GetType().Name, ex.Message, ex.StackTrace);
        }
        
        return result;
    }
    
    public async Task<SchemaFieldOperationResult> UpdateFieldInSchemaAsync(
        string targetSchemaSubject,
        string fieldName,
        UpdateFieldRequest request,
        string modifiedBy)
    {
        var result = new SchemaFieldOperationResult
        {
            Success = false,
            TargetSchemaSubject = targetSchemaSubject
        };
        
        try
        {
            // Get current schema with metadata
            var currentSchemaMetadata = await _schemaRegistry.GetLatestSchemaMetadataBySubjectAsync(targetSchemaSubject);
            if (currentSchemaMetadata == null || currentSchemaMetadata.Schema == null || 
                string.IsNullOrEmpty(currentSchemaMetadata.Schema.SchemaString))
            {
                result.ErrorMessage = $"Schema '{targetSchemaSubject}' not found";
                return result;
            }
            
            var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(
                currentSchemaMetadata.Schema.SchemaString,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            
            if (schema?.Fields == null)
            {
                result.ErrorMessage = "Invalid schema format";
                return result;
            }
            
            result.PreviousVersion = currentSchemaMetadata.Id.ToString();
            
            // Find and update field
            var field = schema.Fields.FirstOrDefault(f => 
                f.Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase));
            
            if (field == null)
            {
                result.ErrorMessage = $"Field '{fieldName}' not found in schema";
                return result;
            }
            
            // Update field properties (with compatibility checks)
            if (!string.IsNullOrEmpty(request.NewDescription))
            {
                field.Doc = request.NewDescription;
            }
            
            // Type changes are dangerous - require explicit confirmation
            if (!string.IsNullOrEmpty(request.NewType) && request.ConfirmTypeChange)
            {
                field.Type = request.NewType;
                result.ModifiedFields.Add($"{fieldName} (type changed to {request.NewType})");
            }
            
            // Register updated schema
            var newSchemaJson = JsonSerializer.Serialize(schema, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            var newVersion = await _schemaRegistry.RegisterSchemaAsync(
                targetSchemaSubject,
                newSchemaJson);
            
            result.NewVersion = newVersion.ToString();
            result.Success = true;
            
            await LogSchemaChangeAsync(
                targetSchemaSubject,
                "UPDATE_FIELD",
                new List<string> { fieldName },
                modifiedBy,
                result.PreviousVersion,
                result.NewVersion);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating field {Field} in schema {Schema}", 
                fieldName, targetSchemaSubject);
            result.ErrorMessage = ex.Message;
        }
        
        return result;
    }
    
    public async Task<SchemaVersionInfo> GetCurrentSchemaVersionAsync(string targetSchemaSubject)
    {
        try
        {
            var schemaMetadata = await _schemaRegistry.GetLatestSchemaMetadataBySubjectAsync(targetSchemaSubject);
            if (schemaMetadata == null || schemaMetadata.Schema == null || 
                string.IsNullOrEmpty(schemaMetadata.Schema.SchemaString))
            {
                return new SchemaVersionInfo
                {
                    Subject = targetSchemaSubject,
                    Schema = string.Empty,
                    Version = "0",
                    FieldCount = 0,
                    Fields = new List<string>()
                };
            }
            
            var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(schemaMetadata.Schema.SchemaString);
            
            return new SchemaVersionInfo
            {
                Subject = targetSchemaSubject,
                Schema = schemaMetadata.Schema.SchemaString,
                Version = schemaMetadata.Id.ToString(),
                FieldCount = schema?.Fields?.Count ?? 0,
                Fields = schema?.Fields?.Select(f => f.Name).ToList() ?? new List<string>()
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting schema version for {Schema}", targetSchemaSubject);
            return new SchemaVersionInfo
            {
                Subject = targetSchemaSubject,
                Schema = string.Empty,
                Version = "0",
                FieldCount = 0,
                Fields = new List<string>()
            };
        }
    }
    
    private async Task LogSchemaChangeAsync(
        string schemaSubject,
        string operation,
        List<string> affectedFields,
        string modifiedBy,
        string? previousVersion,
        string? newVersion)
    {
        try
        {
            var changeLog = new SchemaChangeLog
            {
                SchemaSubject = schemaSubject,
                Operation = operation,
                AffectedFields = JsonSerializer.Serialize(affectedFields),
                ModifiedBy = modifiedBy,
                PreviousVersion = previousVersion,
                NewVersion = newVersion,
                Timestamp = DateTime.UtcNow
            };
            
            _context.SchemaChangeLogs.Add(changeLog);
            await _context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error logging schema change for {Schema}", schemaSubject);
            // Don't fail the operation if logging fails
        }
    }
}

public class NewFieldRequest
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "string";
    public bool IsRequired { get; set; } = false;
    public object? DefaultValue { get; set; }
    public string? Description { get; set; }
}

public class UpdateFieldRequest
{
    public string? NewDescription { get; set; }
    public string? NewType { get; set; }
    public bool ConfirmTypeChange { get; set; } = false;
}

public class SchemaFieldOperationResult
{
    public bool Success { get; set; }
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public string? PreviousVersion { get; set; }
    public string? NewVersion { get; set; }
    public List<string> AddedFields { get; set; } = new();
    public List<string> ModifiedFields { get; set; } = new();
    public List<string> RemovedFields { get; set; } = new();
}

public class SchemaVersionInfo
{
    public string Subject { get; set; } = string.Empty;
    public string Schema { get; set; } = string.Empty;
    public string Version { get; set; } = "0";
    public int FieldCount { get; set; }
    public List<string> Fields { get; set; } = new();
}
