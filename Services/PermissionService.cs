using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;

namespace UserManagementService.Services;

/// <summary>
/// Implementation of permission checking service
/// Supports RBAC and is extensible for future ABAC
/// </summary>
public class PermissionService : IPermissionService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<PermissionService> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public PermissionService(
        ApplicationDbContext context,
        ILogger<PermissionService> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _context = context;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<bool> HasViewPermissionAsync(int userId, string entityType, int? entityId = null)
    {
        return await HasPermissionAsync(userId, entityType, "read", entityId);
    }

    public async Task<bool> HasPermissionAsync(int userId, string entityType, string permission, int? entityId = null)
    {
        try
        {
            // Check if user exists and is active
            var user = await _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null || !user.IsActive)
            {
                _logger.LogWarning("User {UserId} not found or inactive", userId);
                return false;
            }

            // For now, implement basic RBAC logic
            // Future: integrate with EffectivePolicyService for ABAC

            // Check entity type specific permissions
            var normalizedEntityType = entityType.ToLower();

            switch (normalizedEntityType)
            {
                case "user":
                    return await CheckUserEntityPermission(userId, user, permission, entityId);

                case "role":
                    return await CheckRoleEntityPermission(userId, user, permission, entityId);

                // Add more entity types as needed
                // For entities in other services (like web applications in InventoryService),
                // implement similar permission checks in those services
                default:
                    _logger.LogWarning("Unknown entity type: {EntityType}", entityType);
                    return false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking permission for user {UserId} on {EntityType}", userId, entityType);
            return false;
        }
    }

    private async Task<bool> CheckUserEntityPermission(int requestingUserId, Models.User requestingUser, string permission, int? targetUserId)
    {
        // System Administrator check - built-in role with full access to all entities, features, etc.
        // This is the break-glass admin role for the system
        var isSystemAdministrator = requestingUser.UserRoles.Any(ur =>
            ur.Role.RoleName == "SystemAdministrator");

        if (isSystemAdministrator)
        {
            _logger.LogInformation("System Administrator {UserId} accessing entity", requestingUserId);
            return true;
        }

        // AllUsers role check - built-in role, members can view all users
        var hasAllUsersRole = requestingUser.UserRoles.Any(ur => ur.Role.RoleName == "AllUsers");

        // Admin role check - admins have full access
        var isAdmin = requestingUser.UserRoles.Any(ur =>
            ur.Role.RoleName == "Admin" || ur.Role.RoleName == "Administrator" || ur.Role.RoleName == "Administrators");

        // For read/view permissions
        if (permission.ToLower() == "read" || permission.ToLower() == "view")
        {
            // Admins and AllUsers members can view
            if (isAdmin || hasAllUsersRole)
                return true;

            // Users can view themselves
            if (targetUserId.HasValue && targetUserId.Value == requestingUserId)
                return true;

            return false;
        }

        // For write/update/delete permissions - only admins
        if (permission.ToLower() == "write" || permission.ToLower() == "update" || permission.ToLower() == "delete")
        {
            return isAdmin;
        }

        return false;
    }

    private async Task<bool> CheckRoleEntityPermission(int requestingUserId, Models.User requestingUser, string permission, int? targetRoleId)
    {
        // System Administrator check - built-in role with full access to all entities, features, etc.
        var isSystemAdministrator = requestingUser.UserRoles.Any(ur =>
            ur.Role.RoleName == "SystemAdministrator");

        if (isSystemAdministrator)
        {
            _logger.LogInformation("System Administrator {UserId} accessing role entity", requestingUserId);
            return true;
        }

        // Admin role check - admins have full access to roles
        var isAdmin = requestingUser.UserRoles.Any(ur =>
            ur.Role.RoleName == "Admin" || ur.Role.RoleName == "Administrator" || ur.Role.RoleName == "Administrators");

        // For read/view permissions
        if (permission.ToLower() == "read" || permission.ToLower() == "view")
        {
            // Admins can view all roles
            if (isAdmin)
                return true;

            // AllUsers members can view roles (to see available roles)
            var hasAllUsersRole = requestingUser.UserRoles.Any(ur => ur.Role.RoleName == "AllUsers");
            if (hasAllUsersRole)
                return true;

            return false;
        }

        // For write/update/delete permissions - only admins and system administrators
        if (permission.ToLower() == "write" || permission.ToLower() == "update" || permission.ToLower() == "delete")
        {
            // Check if trying to modify system roles
            if (targetRoleId.HasValue)
            {
                var role = await _context.Roles.FindAsync(targetRoleId.Value);
                if (role != null && role.IsSystemRole)
                {
                    // Only system administrators can modify system roles
                    if (!isSystemAdministrator)
                    {
                        _logger.LogWarning("User {UserId} attempted to modify system role {RoleId}", requestingUserId, targetRoleId);
                        return false;
                    }
                }
            }

            return isAdmin;
        }

        return false;
    }
}
