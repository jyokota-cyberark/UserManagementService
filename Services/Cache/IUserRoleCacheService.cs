using UserManagementService.Models.Cache;

namespace UserManagementService.Services.Cache;

public interface IUserRoleCacheService
{
    // User operations
    Task<UserDisplayInfo?> GetUserDisplayAsync(int userId);
    Task<Dictionary<int, UserDisplayInfo>> GetUsersDisplayAsync(IEnumerable<int> userIds);
    Task SetUserDisplayAsync(int userId, UserDisplayInfo info);
    Task RemoveUserDisplayAsync(int userId);

    // Role operations
    Task<RoleDisplayInfo?> GetRoleDisplayAsync(int roleId);
    Task<Dictionary<int, RoleDisplayInfo>> GetRolesDisplayAsync(IEnumerable<int> roleIds);
    Task SetRoleDisplayAsync(int roleId, RoleDisplayInfo info);
    Task RemoveRoleDisplayAsync(int roleId);

    // Bulk seed operations
    Task SeedUsersAsync(IEnumerable<UserDisplayInfo> users);
    Task SeedRolesAsync(IEnumerable<RoleDisplayInfo> roles);

    // Health check
    Task<bool> IsAvailableAsync();
}
