using Confluent.SchemaRegistry;

namespace UserManagementService.Services.SchemaRegistry;

public interface ISchemaRegistryService
{
    /// <summary>
    /// Get the latest schema for an entity type from the schema registry.
    /// </summary>
    Task<Confluent.SchemaRegistry.Schema?> GetSchemaAsync(string entityType);

    /// <summary>
    /// Get the latest registered schema metadata (includes ID and version) for an entity type.
    /// </summary>
    Task<Confluent.SchemaRegistry.RegisteredSchema?> GetLatestSchemaMetadataAsync(string entityType);

    /// <summary>
    /// Register a new schema in the schema registry.
    /// </summary>
    Task<int> RegisterSchemaAsync(string subject, string schemaJson);

    /// <summary>
    /// Validate that data conforms to the schema for the entity type.
    /// </summary>
    Task<bool> ValidateDataAgainstSchemaAsync(string entityType, string dataJson);

    /// <summary>
    /// Check if the schema registry is available and accessible.
    /// </summary>
    Task<bool> IsAvailableAsync();

    /// <summary>
    /// Get all registered subjects (schemas) in the registry.
    /// </summary>
    Task<List<string>> GetSubjectsAsync();

    /// <summary>
    /// Get schema by subject name from the schema registry.
    /// </summary>
    Task<Confluent.SchemaRegistry.Schema?> GetSchemaBySubjectAsync(string subject);

    /// <summary>
    /// Get the latest registered schema metadata by full subject name (without auto-adding -value suffix).
    /// </summary>
    Task<Confluent.SchemaRegistry.RegisteredSchema?> GetLatestSchemaMetadataBySubjectAsync(string subject);
}
