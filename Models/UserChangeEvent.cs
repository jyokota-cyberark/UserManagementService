using System.Text.Json;
using System.Text.Json.Serialization;
using EntityContracts;

namespace UserManagementService.Models;

public class UserChangeEvent : IEntityChangeEvent
{
    // Legacy properties for backward compatibility
    public int UserId { get; set; }
    
    [JsonPropertyName("eventType")]
    public string EventType { get; set; } = string.Empty; // Created, Updated, Deleted
    
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Department { get; set; }
    public string? JobTitle { get; set; }
    public bool IsActive { get; set; }
    
    [JsonPropertyName("eventTimestamp")]
    public DateTime EventTimestamp { get; set; } = DateTime.UtcNow;
    
    // IEntityChangeEvent implementation
    [JsonPropertyName("entityId")]
    public Guid EntityId
    {
        get => Guid.Parse($"00000000-0000-0000-0000-{UserId:D12}");
        set => UserId = int.Parse(value.ToString().Substring(24));
    }
    
    [JsonPropertyName("entityType")]
    public string EntityType { get; set; } = EntityTypes.User;
    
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
    public string SchemaVersion { get; set; } = "User-v1";
    
    [JsonPropertyName("entityData")]
    public string? EntityData { get; set; }

    /// <summary>
    /// Transformed data from transformation engine (JSON string)
    /// </summary>
    public string? TransformedData { get; set; }

    /// <summary>
    /// Generated fields from transformation engine (JSON string)
    /// </summary>
    public string? GeneratedFieldsJson { get; set; }

    /// <summary>
    /// Creates a change event from a User entity with full data serialization.
    /// </summary>
    public static UserChangeEvent FromUser(User user, string operation)
    {
        // Serialize with options to handle circular references
        var serializerOptions = new JsonSerializerOptions
        {
            ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles,
            WriteIndented = false
        };
        
        var entityData = JsonSerializer.Serialize(user, serializerOptions);

        return new UserChangeEvent
        {
            UserId = user.Id,
            EventType = operation,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email,
            Department = user.Department,
            JobTitle = user.JobTitle,
            IsActive = user.IsActive,
            EventTimestamp = DateTime.UtcNow,
            EntityType = EntityTypes.User,
            SchemaVersion = "User-v1",
            EntityData = entityData,
            TransformedData = user.TransformedData,
            GeneratedFieldsJson = user.GeneratedFields
        };
    }
}
