using System.Text.Json;
using System.Text.Json.Serialization;
using EntityContracts;

namespace UserManagementService.Models;

public class RoleChangeEvent : IEntityChangeEvent
{
    public int RoleId { get; set; }

    [JsonPropertyName("eventType")]
    public string EventType { get; set; } = string.Empty; // Created, Updated, Deleted

    public string RoleName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; }

    [JsonPropertyName("eventTimestamp")]
    public DateTime EventTimestamp { get; set; } = DateTime.UtcNow;

    // IEntityChangeEvent implementation
    [JsonPropertyName("entityId")]
    public Guid EntityId
    {
        get => Guid.Parse($"00000001-0000-0000-0000-{RoleId:D12}");
        set => RoleId = int.Parse(value.ToString().Substring(24));
    }

    [JsonPropertyName("entityType")]
    public string EntityType { get; set; } = EntityTypes.Role;

    [JsonPropertyName("operation")]
    public string Operation
    {
        get => EventType;
        set => EventType = value;
    }

    [JsonPropertyName("timestamp")]
    public DateTime Timestamp
    {
        get => EventTimestamp;
        set => EventTimestamp = value;
    }

    [JsonPropertyName("schemaVersion")]
    public string SchemaVersion { get; set; } = "Role-v1";

    [JsonPropertyName("entityData")]
    public string? EntityData { get; set; }

    /// <summary>
    /// Creates a change event from a Role entity with full data serialization.
    /// </summary>
    public static RoleChangeEvent FromRole(Role role, string operation)
    {
        var entityData = JsonSerializer.Serialize(role);

        return new RoleChangeEvent
        {
            RoleId = role.Id,
            EventType = operation,
            RoleName = role.RoleName,
            DisplayName = role.DisplayName,
            Description = role.Description,
            IsActive = role.IsActive,
            EventTimestamp = DateTime.UtcNow,
            EntityType = EntityTypes.Role,
            SchemaVersion = "Role-v1",
            EntityData = entityData
        };
    }
}
