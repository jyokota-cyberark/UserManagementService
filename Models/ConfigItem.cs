using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Models;

/// <summary>
/// Represents a configuration key-value pair stored in the database.
/// Provides persistent storage for sync configuration settings.
/// </summary>
public class ConfigItem
{
    /// <summary>
    /// Configuration key (e.g., "Sync.Strategy", "Kafka.BootstrapServers")
    /// </summary>
    [Key]
    [MaxLength(255)]
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Configuration value. Primitives stored as strings, complex types as JSON strings.
    /// </summary>
    [Required]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// Timestamp when this configuration was last updated
    /// </summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
