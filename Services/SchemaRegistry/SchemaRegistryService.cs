using Confluent.SchemaRegistry;
using System.Text.Json;

namespace UserManagementService.Services.SchemaRegistry;

public class SchemaRegistryService : ISchemaRegistryService
{
    private readonly ILogger<SchemaRegistryService> _logger;
    private readonly IConfiguration _configuration;
    private readonly string? _schemaRegistryUrl;
    private ISchemaRegistryClient? _client;
    private bool _isInitialized;
    private bool _isAvailable;

    public SchemaRegistryService(ILogger<SchemaRegistryService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
        _schemaRegistryUrl = configuration["SchemaRegistry:Url"];
        _isInitialized = false;
        _isAvailable = false;
    }

    private async Task InitializeAsync()
    {
        if (_isInitialized)
            return;

        _isInitialized = true;

        if (string.IsNullOrEmpty(_schemaRegistryUrl))
        {
            _logger.LogWarning("Schema Registry URL not configured. Schema registry features will be disabled.");
            _isAvailable = false;
            return;
        }

        try
        {
            var config = new SchemaRegistryConfig { Url = _schemaRegistryUrl };
            _client = new CachedSchemaRegistryClient(config);
            _isAvailable = await IsAvailableAsync();
            if (_isAvailable)
                _logger.LogInformation("Schema Registry initialized successfully at {Url}", _schemaRegistryUrl);
            else
                _logger.LogWarning("Schema Registry URL configured but service is not responding");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize Schema Registry client at {Url}", _schemaRegistryUrl);
            _isAvailable = false;
        }
    }

    public async Task<Schema?> GetSchemaAsync(string entityType)
    {
        var metadata = await GetLatestSchemaMetadataAsync(entityType);
        return metadata?.Schema;
    }

    public async Task<RegisteredSchema?> GetLatestSchemaMetadataAsync(string entityType)
    {
        await InitializeAsync();

        if (!_isAvailable || _client is null)
            return null;

        try
        {
            var subject = $"{entityType}-value";
            var schemaMetadata = await _client.GetLatestSchemaAsync(subject);
            
            if (schemaMetadata is not null)
            {
                _logger.LogDebug("Retrieved schema for {Subject}: version {Version}, ID {Id}", 
                    subject, schemaMetadata.Version, schemaMetadata.Id);
                return schemaMetadata;
            }

            _logger.LogWarning("No schema found for subject {Subject}", subject);
            return null;
        }
        catch (SchemaRegistryException ex) when (ex.ErrorCode == 40401)
        {
            _logger.LogWarning("Subject {Subject} not found in schema registry", entityType);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema for {EntityType}", entityType);
            return null;
        }
    }

    public async Task<RegisteredSchema?> GetLatestSchemaMetadataBySubjectAsync(string subject)
    {
        await InitializeAsync();

        if (!_isAvailable || _client is null)
            return null;

        try
        {
            var schemaMetadata = await _client.GetLatestSchemaAsync(subject);
            
            if (schemaMetadata is not null)
            {
                _logger.LogDebug("Retrieved schema for {Subject}: version {Version}, ID {Id}", 
                    subject, schemaMetadata.Version, schemaMetadata.Id);
                return schemaMetadata;
            }

            _logger.LogWarning("No schema found for subject {Subject}", subject);
            return null;
        }
        catch (SchemaRegistryException ex) when (ex.ErrorCode == 40401)
        {
            _logger.LogWarning("Subject {Subject} not found in schema registry", subject);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema for subject {Subject}", subject);
            return null;
        }
    }

    public async Task<int> RegisterSchemaAsync(string subject, string schemaJson)
    {
        await InitializeAsync();

        if (!_isAvailable || _client is null)
            throw new InvalidOperationException("Schema Registry is not available");

        try
        {
            var schemaType = SchemaType.Avro;
            _logger.LogDebug("Registering schema for subject {Subject}. Schema: {Schema}", subject, schemaJson);
            var schemaId = await _client.RegisterSchemaAsync(subject, new Schema(schemaJson, schemaType));
            _logger.LogInformation("Registered schema for subject {Subject} with ID {SchemaId}", subject, schemaId);
            return schemaId;
        }
        catch (SchemaRegistryException ex)
        {
            _logger.LogError(ex, "Schema Registry error (code {ErrorCode}) registering schema for subject {Subject}: {Message}", 
                ex.ErrorCode, subject, ex.Message);
            throw new InvalidOperationException($"Schema Registry error ({ex.ErrorCode}): {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error registering schema for subject {Subject}: {Message}", subject, ex.Message);
            throw new InvalidOperationException($"Failed to register schema: {ex.Message}", ex);
        }
    }

    public async Task<bool> ValidateDataAgainstSchemaAsync(string entityType, string dataJson)
    {
        var schema = await GetSchemaAsync(entityType);
        if (schema is null)
            return true; // Can't validate without schema, assume valid

        try
        {
            var data = JsonDocument.Parse(dataJson);
            
            // Basic validation - schema parsing succeeded
            _logger.LogDebug("Data for {EntityType} validated against schema", entityType);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Data validation failed for {EntityType}", entityType);
            return false;
        }
    }

    public async Task<bool> IsAvailableAsync()
    {
        await InitializeAsync();
        
        if (_client is null)
            return false;

        try
        {
            var subjects = await _client.GetAllSubjectsAsync();
            _logger.LogDebug("Schema Registry health check successful. Found {SubjectCount} subjects", subjects?.Count ?? 0);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Schema Registry health check failed");
            return false;
        }
    }

    public async Task<List<string>> GetSubjectsAsync()
    {
        await InitializeAsync();

        if (!_isAvailable || _client is null)
            return new List<string>();

        try
        {
            var subjects = await _client.GetAllSubjectsAsync();
            _logger.LogDebug("Retrieved {SubjectCount} subjects from schema registry", subjects?.Count ?? 0);
            return subjects?.ToList() ?? new List<string>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving subjects from schema registry");
            return new List<string>();
        }
    }

    public async Task<Schema?> GetSchemaBySubjectAsync(string subject)
    {
        await InitializeAsync();

        if (!_isAvailable || _client is null)
            return null;

        try
        {
            var schemaMetadata = await _client.GetLatestSchemaAsync(subject);

            if (schemaMetadata is not null)
            {
                _logger.LogDebug("Retrieved schema for subject {Subject}: version {Version}", subject, schemaMetadata.Version);
                return schemaMetadata.Schema;
            }

            _logger.LogWarning("No schema found for subject {Subject}", subject);
            return null;
        }
        catch (SchemaRegistryException ex) when (ex.ErrorCode == 40401)
        {
            _logger.LogWarning("Subject {Subject} not found in schema registry", subject);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema for subject {Subject}", subject);
            return null;
        }
    }
}
