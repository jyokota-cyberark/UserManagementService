using UserManagementService.Models;
using TransformationEngine.Integration.Services;
using UserManagementService.Services.SchemaRegistry;
using System.Text.Json;
using TransformationEngine.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;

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
    private readonly IFieldMappingService _fieldMappingService;
    private readonly IDynamicEventBuilder _eventBuilder;
    private readonly ApplicationDbContext _context;
    private readonly IPolicyEvaluationService? _policyEvaluationService;

    public UserSyncService(
        IConfigurableKafkaProducerService kafkaProducer,
        ISyncHistoryService syncHistoryService,
        IConfigService configService,
        ILogger<UserSyncService> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ISyncNotificationService syncNotificationService,
        UserManagementService.Services.SchemaRegistry.ISchemaRegistryService schemaRegistryService,
        IFieldMappingService fieldMappingService,
        IDynamicEventBuilder eventBuilder,
        ApplicationDbContext context,
        IPolicyEvaluationService? policyEvaluationService = null)
    {
        _kafkaProducer = kafkaProducer;
        _syncHistoryService = syncHistoryService;
        _configService = configService;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _syncNotificationService = syncNotificationService;
        _schemaRegistryService = schemaRegistryService;
        _fieldMappingService = fieldMappingService;
        _eventBuilder = eventBuilder;
        _context = context;
        _policyEvaluationService = policyEvaluationService;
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
            // Check if dynamic events are enabled
            var enableDynamicEvents = _configuration.GetValue<bool>("FeatureFlags:EnableDynamicEvents", false);

            if (enableDynamicEvents && !string.IsNullOrEmpty(userEvent.TransformedData))
            {
                // Publish as dynamic event with field mappings and policies
                await PublishAsDynamicEventAsync(userEvent);
            }
            else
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

                // Publish legacy format
                await _kafkaProducer.PublishUserChangeEventAsync(userEvent);
            }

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

    private async Task PublishAsDynamicEventAsync(UserChangeEvent userEvent)
    {
        try
        {
            _logger.LogDebug("Publishing user {UserId} as dynamic event", userEvent.UserId);

            // Build source data from UserChangeEvent (including GeneratedFields + TransformedData)
            var sourceData = new Dictionary<string, object?>
            {
                ["id"] = userEvent.UserId,
                ["firstName"] = userEvent.FirstName,
                ["lastName"] = userEvent.LastName,
                ["email"] = userEvent.Email,
                ["department"] = userEvent.Department,
                ["jobTitle"] = userEvent.JobTitle,
                ["isActive"] = userEvent.IsActive,
                ["eventTimestamp"] = userEvent.EventTimestamp
            };

            // Add transformed data if available
            if (!string.IsNullOrEmpty(userEvent.TransformedData))
            {
                sourceData["_transformed"] = userEvent.TransformedData;
            }

            // Merge generated fields if available (transformation results)
            if (!string.IsNullOrEmpty(userEvent.GeneratedFieldsJson))
            {
                try
                {
                    var generatedFields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                        userEvent.GeneratedFieldsJson);
                    
                    if (generatedFields != null)
                    {
                        foreach (var kvp in generatedFields)
                        {
                            // Convert JsonElement to appropriate type and add to source data
                            sourceData[kvp.Key] = ConvertJsonElement(kvp.Value);
                        }
                        
                        _logger.LogDebug("Merged {Count} generated fields for user {UserId}", 
                            generatedFields.Count, userEvent.UserId);
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "Failed to deserialize GeneratedFields for user {UserId}", 
                        userEvent.UserId);
                }
            }

            // Apply field mappings (if enabled)
            var enableFieldMappings = _configuration.GetValue<bool>("FeatureFlags:EnableFieldMappings", false);
            var mappedData = sourceData;

            if (enableFieldMappings && _fieldMappingService != null)
            {
                _logger.LogDebug("Applying field mappings for user {UserId}", userEvent.UserId);
                
                try
                {
                    // 1. Fetch user with roles for permission evaluation context
                    var user = await _context.Users
                        .Include(u => u.UserRoles)
                            .ThenInclude(ur => ur.Role)
                        .FirstOrDefaultAsync(u => u.Id == userEvent.UserId);
                    
                    // 2. Build permission evaluation context with role information
                    PermissionEvaluationContext? evalContext = null;
                    
                    if (user != null)
                    {
                        var roleIds = user.UserRoles.Select(ur => ur.RoleId).ToList();
                        var roleNames = user.UserRoles.Select(ur => ur.Role.RoleName).ToList();
                        
                        evalContext = new PermissionEvaluationContext
                        {
                            Principal = new PrincipalInfo
                            {
                                Id = userEvent.UserId,
                                Type = "User",
                                RoleIds = roleIds,
                                RoleNames = roleNames,
                                Attributes = new Dictionary<string, object>
                                {
                                    ["email"] = user.Email ?? "",
                                    ["department"] = user.Department ?? "",
                                    ["jobTitle"] = user.JobTitle ?? "",
                                    ["isActive"] = user.IsActive
                                }
                            },
                            TenantId = 1,
                            Timestamp = DateTime.UtcNow,
                            Attributes = new Dictionary<string, object>
                            {
                                ["eventType"] = userEvent.EventType,
                                ["hasGeneratedFields"] = !string.IsNullOrEmpty(userEvent.GeneratedFieldsJson)
                            }
                        };
                        
                        _logger.LogDebug(
                            "Built evaluation context for user {UserId} with {RoleCount} roles: {Roles}",
                            userEvent.UserId, roleNames.Count, string.Join(", ", roleNames));
                    }
                    
                    // 3. Get mappings for User -> user-changes-value
                    var mappings = await _fieldMappingService.GetMappingsForPairAsync("User", "user-changes-value");
                    
                    if (mappings != null && mappings.Any())
                    {
                        // Convert DTOs to entities for ApplyMappingsWithContextAsync
                        var fieldMappings = mappings.Select(m => new FieldMapping
                        {
                            Id = m.Id,
                            EntityType = m.EntityType,
                            TargetSchemaSubject = m.TargetSchemaSubject,
                            SourceFieldName = m.SourceFieldName,
                            TargetFieldName = m.TargetFieldName,
                            MappingType = m.MappingType,
                            TransformationRuleId = m.TransformationRuleId,
                            IsActive = m.IsActive,
                            CustomExpression = m.CustomExpression
                        }).ToList();
                        
                        // 4. Apply mappings with enriched context
                        mappedData = await _fieldMappingService.ApplyMappingsWithContextAsync(
                            sourceData, 
                            fieldMappings, 
                            evalContext);
                        
                        _logger.LogDebug(
                            "Field mappings applied with context: {SourceFields} → {TargetFields} fields", 
                            sourceData.Count, mappedData.Count);
                    }
                    else
                    {
                        _logger.LogDebug("No field mappings found for User -> user-changes-value, using source data as-is");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to apply field mappings for user {UserId}, using source data", 
                        userEvent.UserId);
                    mappedData = sourceData; // Fallback to unmapped data
                }
            }

            // Build dynamic event with correlation ID
            var metadata = new Dictionary<string, string>
            {
                ["userId"] = userEvent.UserId.ToString(),
                ["source"] = "UserManagementService",
                ["eventTimestamp"] = userEvent.EventTimestamp.ToString("O")
            };

            var dynamicEvent = await _eventBuilder.BuildEventAsync(
                entityType: "User",
                entityId: userEvent.UserId.ToString(),
                eventType: userEvent.EventType,
                data: mappedData,
                targetSchemaSubject: "user-changes-value",
                metadata: metadata
            );

            _logger.LogDebug(
                "Built dynamic event for user {UserId} with correlation ID {CorrelationId}",
                userEvent.UserId, dynamicEvent.CorrelationId);

            // Publish dynamic event to Kafka
            await _kafkaProducer.PublishDynamicEventAsync(dynamicEvent);

            _logger.LogInformation(
                "Published user {UserId} as dynamic event (type: {EventType}, fields: {FieldCount}, correlationId: {CorrelationId})",
                userEvent.UserId, userEvent.EventType, mappedData.Count, dynamicEvent.CorrelationId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish user {UserId} as dynamic event, falling back to legacy format", userEvent.UserId);

            // Fallback to legacy format
            await _kafkaProducer.PublishUserChangeEventAsync(userEvent);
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

    // Helper method to convert JsonElement to appropriate type
    private object? ConvertJsonElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Array => element.EnumerateArray().Select(ConvertJsonElement).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(p => p.Name, p => ConvertJsonElement(p.Value)),
            _ => element.ToString()
        };
    }
}
