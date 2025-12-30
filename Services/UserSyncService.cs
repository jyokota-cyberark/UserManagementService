using UserManagementService.Models;
using TransformationEngine.Integration.Services;
using UserManagementService.Services.SchemaRegistry;
using System.Text.Json;

namespace UserManagementService.Services;

public interface IUserSyncService
{
    Task<bool> SyncUserChangeAsync(UserChangeEvent userEvent);
}

public class UserSyncService : IUserSyncService
{
    private readonly IConfigurableKafkaProducerService _kafkaProducer;
    private readonly ISyncHistoryService _syncHistoryService;
    private readonly IConfigService _configService;
    private readonly ILogger<UserSyncService> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ISyncNotificationService _syncNotificationService;
    private readonly UserManagementService.Services.SchemaRegistry.ISchemaRegistryService _schemaRegistryService;

    public UserSyncService(
        IConfigurableKafkaProducerService kafkaProducer,
        ISyncHistoryService syncHistoryService,
        IConfigService configService,
        ILogger<UserSyncService> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ISyncNotificationService syncNotificationService,
        UserManagementService.Services.SchemaRegistry.ISchemaRegistryService schemaRegistryService)
    {
        _kafkaProducer = kafkaProducer;
        _syncHistoryService = syncHistoryService;
        _configService = configService;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _syncNotificationService = syncNotificationService;
        _schemaRegistryService = schemaRegistryService;
    }

    public async Task<bool> SyncUserChangeAsync(UserChangeEvent userEvent)
    {
        // Get sync strategy from database config
        var syncStrategy = await _configService.GetValueAsync("Sync.Strategy");
        
        if (string.IsNullOrEmpty(syncStrategy))
        {
            syncStrategy = "Kafka"; // Default
        }

        _logger.LogInformation($"Syncing user change using strategy: {syncStrategy}");

        // Execute sync based on strategy
        switch (syncStrategy.ToLower())
        {
            case "kafka":
                return await SyncViaKafkaAsync(userEvent);

            case "direct":
                return await SyncDirectAsync(userEvent);

            case "http":
                return await SyncViaHttpAsync(userEvent);

            case "all":
                // Sync via all methods - consider success if any method succeeds
                var kafkaResult = await SyncViaKafkaAsync(userEvent);
                var directResult = await SyncDirectAsync(userEvent);
                var httpResult = await SyncViaHttpAsync(userEvent);
                return kafkaResult || directResult || httpResult;

            case "fallback":
                // Try Kafka first, fallback to HTTP on failure
                var kafkaSuccess = await SyncViaKafkaAsync(userEvent);
                if (!kafkaSuccess)
                {
                    return await SyncViaHttpAsync(userEvent);
                }
                return true;

            default:
                _logger.LogWarning($"Unknown sync strategy: {syncStrategy}");
                await _syncHistoryService.LogSyncAsync(
                    syncType: $"UnknownStrategy",
                    description: $"Unknown sync strategy: {syncStrategy}",
                    userId: userEvent.UserId,
                    userName: $"{userEvent.FirstName} {userEvent.LastName}",
                    status: "Failed",
                    errorMessage: $"Strategy '{syncStrategy}' is not recognized"
                );
                return false;
        }
    }

    private async Task<bool> SyncViaKafkaAsync(UserChangeEvent userEvent)
    {
        try
        {
            // Validate against schema registry before publishing (if enabled)
            var validateBeforePublish = _configuration.GetValue<bool>("Transformation:SchemaRegistry:ValidateBeforePublish", false);
            
            if (validateBeforePublish)
            {
                var eventJson = JsonSerializer.Serialize(userEvent);
                var isValid = await _schemaRegistryService.ValidateDataAgainstSchemaAsync("User", eventJson);
                
                if (!isValid)
                {
                    _logger.LogWarning("User event for user {UserId} failed schema validation", userEvent.UserId);
                    
                    await _syncHistoryService.LogSyncAsync(
                        syncType: $"Kafka{userEvent.EventType}",
                        description: "Failed schema validation",
                        userId: userEvent.UserId,
                        userName: $"{userEvent.FirstName} {userEvent.LastName}",
                        status: "Failed",
                        errorMessage: "Schema validation failed"
                    );
                    
                    return false;
                }
                
                _logger.LogDebug("User event for user {UserId} passed schema validation", userEvent.UserId);
            }
            
            // Kafka producer already logs its own sync history
            await _kafkaProducer.PublishUserChangeEventAsync(userEvent);
            
            // Notify SignalR clients about the sync event
            await _syncNotificationService.NotifySyncEvent(userEvent.EventType, userEvent, "Kafka");
            
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kafka sync failed");
            return false;
        }
    }

    private async Task<bool> SyncDirectAsync(UserChangeEvent userEvent)
    {
        try
        {
            // Direct sync would write directly to the inventory database
            // This is a placeholder - actual implementation would connect to inventorypoc_inventory database
            _logger.LogInformation($"Direct sync not implemented - would sync user {userEvent.UserId} directly to database");
            
            await _syncHistoryService.LogSyncAsync(
                syncType: $"Direct{userEvent.EventType}",
                description: $"Direct database sync (not implemented)",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Skipped",
                errorMessage: "Direct sync not implemented"
            );
            
            return false; // Not implemented yet
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Direct sync failed");
            
            await _syncHistoryService.LogSyncAsync(
                syncType: $"Direct{userEvent.EventType}",
                description: $"Failed to perform direct database sync",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Failed",
                errorMessage: ex.Message
            );
            
            return false;
        }
    }

    private async Task<bool> SyncViaHttpAsync(UserChangeEvent userEvent)
    {
        try
        {
            var httpEndpoint = await _configService.GetValueAsync("HttpSync.Endpoint") 
                            ?? _configuration["HttpSync:Endpoint"];
            
            if (string.IsNullOrEmpty(httpEndpoint))
            {
                _logger.LogWarning("HTTP sync endpoint not configured");
                
                await _syncHistoryService.LogSyncAsync(
                    syncType: $"Http{userEvent.EventType}",
                    description: $"HTTP endpoint not configured",
                    userId: userEvent.UserId,
                    userName: $"{userEvent.FirstName} {userEvent.LastName}",
                    status: "Skipped",
                    errorMessage: "HttpSync.Endpoint not configured"
                );
                
                return false;
            }

            var httpClient = _httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromSeconds(30);

            // Convert UserChangeEvent to generic InventoryChangeEvent format
            var inventoryEvent = new
            {
                InventoryType = "user",
                EventType = userEvent.EventType,
                SourceItemId = userEvent.UserId.ToString(),
                Data = new Dictionary<string, object?>
                {
                    ["UserId"] = userEvent.UserId,
                    ["FirstName"] = userEvent.FirstName,
                    ["LastName"] = userEvent.LastName,
                    ["Email"] = userEvent.Email,
                    ["Department"] = userEvent.Department,
                    ["JobTitle"] = userEvent.JobTitle,
                    ["IsActive"] = userEvent.IsActive
                },
                EventTimestamp = userEvent.EventTimestamp,
                Source = "UserManagementService"
            };

            var response = await httpClient.PostAsJsonAsync(httpEndpoint, inventoryEvent);
            
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation($"HTTP sync successful for user {userEvent.UserId}");
                
                // Notify SignalR clients about the sync event
                await _syncNotificationService.NotifySyncEvent(userEvent.EventType, userEvent, "HTTP");
                
                await _syncHistoryService.LogSyncAsync(
                    syncType: $"Http{userEvent.EventType}",
                    description: $"Successfully sent via HTTP to {httpEndpoint}",
                    userId: userEvent.UserId,
                    userName: $"{userEvent.FirstName} {userEvent.LastName}",
                    status: "Success"
                );
                
                return true;
            }
            else
            {
                _logger.LogError($"HTTP sync failed with status: {response.StatusCode}");
                
                await _syncHistoryService.LogSyncAsync(
                    syncType: $"Http{userEvent.EventType}",
                    description: $"HTTP request failed",
                    userId: userEvent.UserId,
                    userName: $"{userEvent.FirstName} {userEvent.LastName}",
                    status: "Failed",
                    errorMessage: $"HTTP {response.StatusCode}: {response.ReasonPhrase}"
                );
                
                return false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HTTP sync failed");
            
            await _syncHistoryService.LogSyncAsync(
                syncType: $"Http{userEvent.EventType}",
                description: $"Failed to send via HTTP",
                userId: userEvent.UserId,
                userName: $"{userEvent.FirstName} {userEvent.LastName}",
                status: "Failed",
                errorMessage: ex.Message
            );
            
            return false;
        }
    }
}
