using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;

namespace UserManagementService.Services;

/// <summary>
/// Service for building dynamic entity events for Kafka publishing
/// </summary>
public interface IDynamicEventBuilder
{
    Task<DynamicEntityEvent> BuildEventAsync(
        string entityType,
        string entityId,
        string eventType,
        Dictionary<string, object?> data,
        string? targetSchemaSubject = null,
        Dictionary<string, string>? metadata = null);
}

public class DynamicEventBuilder : IDynamicEventBuilder
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<DynamicEventBuilder> _logger;
    
    public DynamicEventBuilder(
        ApplicationDbContext context,
        ILogger<DynamicEventBuilder> logger)
    {
        _context = context;
        _logger = logger;
    }
    
    public async Task<DynamicEntityEvent> BuildEventAsync(
        string entityType,
        string entityId,
        string eventType,
        Dictionary<string, object?> data,
        string? targetSchemaSubject = null,
        Dictionary<string, string>? metadata = null)
    {
        var schemaVersion = await GetSchemaVersionAsync(targetSchemaSubject ?? $"{entityType.ToLower()}-entity");
        
        var dynamicEvent = new DynamicEntityEvent
        {
            EntityType = entityType,
            EntityId = entityId,
            EventType = eventType,
            Data = data,
            Timestamp = DateTime.UtcNow,
            SchemaVersion = schemaVersion,
            CorrelationId = metadata?.GetValueOrDefault("correlationId") ?? Guid.NewGuid().ToString(),
            Metadata = metadata ?? new Dictionary<string, string>()
        };
        
        _logger.LogDebug(
            "Built dynamic event: EntityType={EntityType}, EntityId={EntityId}, EventType={EventType}, SchemaVersion={SchemaVersion}",
            entityType, entityId, eventType, schemaVersion);
        
        return dynamicEvent;
    }
    
    private async Task<string> GetSchemaVersionAsync(string schemaSubject)
    {
        // Try to get from configuration
        var version = await _context.Config
            .Where(c => c.Key == $"SchemaVersion.{schemaSubject}")
            .Select(c => c.Value)
            .FirstOrDefaultAsync();
        
        return version ?? "v1";
    }
}

/// <summary>
/// Dynamic entity event model for flexible Kafka publishing
/// </summary>
public class DynamicEntityEvent
{
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;  // Created, Updated, Deleted, PolicyUpdated
    public DateTime Timestamp { get; set; }
    public string SchemaVersion { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    
    /// <summary>
    /// Mapped data according to field mappings
    /// </summary>
    public Dictionary<string, object?> Data { get; set; } = new();
    
    /// <summary>
    /// Additional metadata about the event
    /// </summary>
    public Dictionary<string, string> Metadata { get; set; } = new();
}
