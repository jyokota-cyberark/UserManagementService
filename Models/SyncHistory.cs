using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Models;

public class SyncHistory
{
    [Key]
    public int Id { get; set; }
    
    [Required]
    [StringLength(50)]
    public string SyncType { get; set; } = string.Empty; // "UserCreated", "UserUpdated", "UserDeleted", "KafkaPublished"
    
    [StringLength(200)]
    public string? Description { get; set; }
    
    public int? UserId { get; set; } // Optional - for individual user syncs
    
    [StringLength(100)]
    public string? UserName { get; set; } // Denormalized for quick display
    
    public int RecordsAffected { get; set; } = 1;
    
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    
    [StringLength(20)]
    public string Status { get; set; } = "Success"; // "Success", "Failed", "Skipped"
    
    [StringLength(500)]
    public string? ErrorMessage { get; set; }
}
