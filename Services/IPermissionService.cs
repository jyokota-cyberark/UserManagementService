namespace UserManagementService.Services;

/// <summary>
/// Service for checking user permissions on entities
/// </summary>
public interface IPermissionService
{
    /// <summary>
    /// Check if a user has permission to view an entity of a specific type
    /// </summary>
    /// <param name="userId">User ID</param>
    /// <param name="entityType">Entity type (e.g., "user", "application")</param>
    /// <param name="entityId">Optional specific entity ID</param>
    /// <returns>True if user has permission, false otherwise</returns>
    Task<bool> HasViewPermissionAsync(int userId, string entityType, int? entityId = null);

    /// <summary>
    /// Check if a user has a specific permission on an entity type
    /// </summary>
    /// <param name="userId">User ID</param>
    /// <param name="entityType">Entity type (e.g., "user", "application")</param>
    /// <param name="permission">Permission to check (e.g., "read", "write", "delete")</param>
    /// <param name="entityId">Optional specific entity ID</param>
    /// <returns>True if user has permission, false otherwise</returns>
    Task<bool> HasPermissionAsync(int userId, string entityType, string permission, int? entityId = null);
}
