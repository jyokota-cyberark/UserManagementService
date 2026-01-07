using EntityContracts.Serialization;

namespace UserManagementService.Services.SchemaRegistry;

/// <summary>
/// Adapter to bridge UserManagementService's ISchemaRegistryService to EntityContracts' ISchemaRegistryAdapter
/// </summary>
public class SchemaRegistryAdapter : ISchemaRegistryAdapter
{
    private readonly ISchemaRegistryService _schemaRegistryService;
    private readonly ILogger<SchemaRegistryAdapter> _logger;
    private readonly Dictionary<int, string> _schemaCache = new();

    public SchemaRegistryAdapter(
        ISchemaRegistryService schemaRegistryService,
        ILogger<SchemaRegistryAdapter> logger)
    {
        _schemaRegistryService = schemaRegistryService;
        _logger = logger;
    }

    public async Task<int> RegisterSchemaAsync(string subject, string schemaDefinition)
    {
        try
        {
            var schemaId = await _schemaRegistryService.RegisterSchemaAsync(subject, schemaDefinition);
            _schemaCache[schemaId] = schemaDefinition;
            return schemaId;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to register schema for subject {Subject}", subject);
            throw;
        }
    }

    public async Task<string> GetSchemaByIdAsync(int schemaId)
    {
        if (_schemaCache.TryGetValue(schemaId, out var cached))
        {
            return cached;
        }

        // Confluent.SchemaRegistry doesn't have GetSchemaByIdAsync directly,
        // so we'll need to work around this limitation
        _logger.LogWarning("GetSchemaByIdAsync not fully supported - returning empty schema");
        return "{}";
    }

    public async Task<(int id, string schema)> GetLatestSchemaAsync(string subject)
    {
        try
        {
            var schemaMetadata = await _schemaRegistryService.GetSchemaBySubjectAsync(subject);
            if (schemaMetadata != null)
            {
#pragma warning disable CS0618 // Type or member is obsolete
                return (schemaMetadata.Id, schemaMetadata.SchemaString ?? "{}");
#pragma warning restore CS0618 // Type or member is obsolete
            }
            return (0, "{}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get latest schema for subject {Subject}", subject);
            throw;
        }
    }

    public Task<bool> TestCompatibilityAsync(string subject, string schemaDefinition)
    {
        // Not implemented in base ISchemaRegistryService
        _logger.LogDebug("TestCompatibilityAsync not implemented - returning true");
        return Task.FromResult(true);
    }

    public Task<List<int>> GetSchemaVersionsAsync(string subject)
    {
        // Not implemented in base ISchemaRegistryService
        _logger.LogDebug("GetSchemaVersionsAsync not implemented - returning empty list");
        return Task.FromResult(new List<int>());
    }
}
