using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Models;

public class Role
{
    [Key]
    [Description("Unique identifier for the role")]
    public int Id { get; set; }

    [Required]
    [StringLength(100)]
    [Description("Internal role name for identification and permission checks")]
    public string RoleName { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    [Description("Display name for UI presentation")]
    public string DisplayName { get; set; } = string.Empty;

    [StringLength(500)]
    [Description("Detailed description of the role's purpose and permissions")]
    public string? Description { get; set; }

    [Description("Whether this is a system-defined role")]
    public bool IsSystemRole { get; set; } = false;

    [Description("Whether the role is currently active and usable")]
    public bool IsActive { get; set; } = true;

    [Description("When the role was created")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Description("When the role was last updated")]
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public virtual ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    public virtual ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
    
    // Role-to-role relationships
    [Description("Roles that inherit from this role")]
    public virtual ICollection<RoleRole> ParentRoles { get; set; } = new List<RoleRole>();
    
    [Description("Roles that this role inherits from")]
    public virtual ICollection<RoleRole> ChildRoles { get; set; } = new List<RoleRole>();
}

public static class SystemRoles
{
    public const string Administrators = "Administrators";
    public const string AllUsers = "AllUsers";
}
