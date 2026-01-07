namespace UserManagementService.Models;

/// <summary>
/// Context for permission evaluation during field transformations
/// </summary>
public class PermissionEvaluationContext
{
    /// <summary>
    /// Principal (user/role/group) being evaluated
    /// </summary>
    public PrincipalInfo Principal { get; set; } = new();

    /// <summary>
    /// Resource being accessed
    /// </summary>
    public ResourceInfo Resource { get; set; } = new();

    /// <summary>
    /// Action being performed
    /// </summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// Current timestamp
    /// </summary>
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Request IP address
    /// </summary>
    public string? IpAddress { get; set; }

    /// <summary>
    /// Additional context attributes
    /// </summary>
    public Dictionary<string, object> Attributes { get; set; } = new();

    /// <summary>
    /// Tenant ID
    /// </summary>
    public int? TenantId { get; set; }
}

/// <summary>
/// Principal (user/role/group) information
/// </summary>
public class PrincipalInfo
{
    /// <summary>
    /// Principal ID
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Principal type (User, Role, Group)
    /// </summary>
    public string Type { get; set; } = "User";

    /// <summary>
    /// Principal attributes
    /// </summary>
    public Dictionary<string, object> Attributes { get; set; } = new();

    /// <summary>
    /// Role IDs the principal belongs to
    /// </summary>
    public List<int> RoleIds { get; set; } = new();

    /// <summary>
    /// Role names the principal belongs to
    /// </summary>
    public List<string> RoleNames { get; set; } = new();

    /// <summary>
    /// Group IDs the principal belongs to
    /// </summary>
    public List<int> GroupIds { get; set; } = new();
}

/// <summary>
/// Resource information
/// </summary>
public class ResourceInfo
{
    /// <summary>
    /// Resource ID
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Resource type (Application, Database, File, etc.)
    /// </summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// Resource attributes
    /// </summary>
    public Dictionary<string, object> Attributes { get; set; } = new();

    /// <summary>
    /// Owner principal ID
    /// </summary>
    public int? OwnerId { get; set; }

    /// <summary>
    /// Classification level
    /// </summary>
    public string? Classification { get; set; }
}
