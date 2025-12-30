using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace UserManagementService.Models;

/// <summary>
/// Represents a permission that can be assigned to a role
/// </summary>
public class Permission
{
    [Key]
    [Description("Unique identifier for the permission")]
    public int Id { get; set; }

    [Required]
    [StringLength(100)]
    [Description("Name of the permission in the system")]
    public string PermissionName { get; set; } = string.Empty;

    [StringLength(300)]
    [Description("Description of what this permission allows")]
    public string? Description { get; set; }

    [Required]
    [StringLength(50)]
    [Description("Category or grouping for related permissions")]
    public string Category { get; set; } = string.Empty;

    [Description("Whether the permission is currently active")]
    public bool IsActive { get; set; } = true;

    [Description("When the permission was created")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public virtual ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}

/// <summary>
/// Maps permissions to roles (many-to-many)
/// </summary>
[Table("RolePermissions")]
public class RolePermission
{
    [Key]
    [Description("Unique identifier for this role-permission assignment")]
    public int Id { get; set; }

    [ForeignKey(nameof(Role))]
    [Description("ID of the role this permission is assigned to")]
    public int RoleId { get; set; }

    [ForeignKey(nameof(Permission))]
    [Description("ID of the permission being assigned")]
    public int PermissionId { get; set; }

    [Description("When this permission was assigned to the role")]
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public virtual Role Role { get; set; } = null!;
    public virtual Permission Permission { get; set; } = null!;
}
