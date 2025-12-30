using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace UserManagementService.Models;

/// <summary>
/// Represents a relationship between two roles where one role can inherit permissions/members from another
/// </summary>
public class RoleRole
{
    [Key]
    public int Id { get; set; }

    [Required]
    [ForeignKey("ParentRole")]
    [Description("The parent role that is being extended")]
    public int ParentRoleId { get; set; }

    [Required]
    [ForeignKey("ChildRole")]
    [Description("The child role being added to the parent")]
    public int ChildRoleId { get; set; }

    [Description("When this role relationship was created")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public virtual Role? ParentRole { get; set; }
    public virtual Role? ChildRole { get; set; }
}
