using EntityContracts;
using EntityContracts.Serialization;
using UserManagementService.Models;

namespace UserManagementService.Services.SchemaRegistry;

/// <summary>
/// Background service that registers common schemas at startup
/// </summary>
public class SchemaInitializationService : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SchemaInitializationService> _logger;
    private readonly IConfiguration _configuration;

    public SchemaInitializationService(
        IServiceProvider serviceProvider,
        ILogger<SchemaInitializationService> logger,
        IConfiguration configuration)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Check if Schema Registry is enabled
        var useSchemaRegistry = _configuration.GetValue<bool>("Kafka:Serialization:UseSchemaRegistry");
        if (!useSchemaRegistry)
        {
            _logger.LogInformation("Schema Registry disabled - skipping schema initialization");
            return;
        }

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var schemaRegistryAdapter = scope.ServiceProvider.GetService<ISchemaRegistryAdapter>();
            var avroConverter = scope.ServiceProvider.GetRequiredService<IAvroConverter>();

            if (schemaRegistryAdapter == null)
            {
                _logger.LogWarning("ISchemaRegistryAdapter not available - skipping schema initialization");
                return;
            }

            _logger.LogInformation("🔧 Initializing schemas in Schema Registry...");

            // Register DynamicEntityEvent schema (Phase 3: unified dynamic schema)
            // This replaces legacy UserChangeEvent, RoleChangeEvent, etc.
            await RegisterSchemaAsync<DynamicEntityEvent>(
                schemaRegistryAdapter, 
                avroConverter, 
                "entity-changes-value",
                cancellationToken);

            _logger.LogInformation("✅ Schema initialization completed successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Failed to initialize schemas - continuing anyway");
        }
    }

    private async Task RegisterSchemaAsync<T>(
        ISchemaRegistryAdapter schemaRegistry,
        IAvroConverter avroConverter,
        string subject,
        CancellationToken cancellationToken)
    {
        try
        {
            var schema = avroConverter.GenerateSchema(typeof(T));
            var schemaId = await schemaRegistry.RegisterSchemaAsync(subject, schema);
            _logger.LogInformation("✅ Registered schema: {Subject} (ID: {SchemaId})", subject, schemaId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "⚠️  Failed to register schema: {Subject}", subject);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
