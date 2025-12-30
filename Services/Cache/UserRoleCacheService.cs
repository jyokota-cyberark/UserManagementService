using UserManagementService.Models.Cache;
using StackExchange.Redis;

namespace UserManagementService.Services.Cache;

public class UserRoleCacheService : IUserRoleCacheService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<UserRoleCacheService> _logger;
    private int _consecutiveFailures = 0;
    private DateTime? _circuitOpenedAt = null;
    private const int FailureThreshold = 3;
    private readonly TimeSpan _circuitResetTimeout = TimeSpan.FromMinutes(1);

    public UserRoleCacheService(
        IConnectionMultiplexer redis,
        ILogger<UserRoleCacheService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    private bool IsCircuitOpen()
    {
        if (_circuitOpenedAt == null) return false;

        if (DateTime.UtcNow - _circuitOpenedAt.Value > _circuitResetTimeout)
        {
            _circuitOpenedAt = null;
            _consecutiveFailures = 0;
            _logger.LogInformation("Circuit breaker reset after timeout");
            return false;
        }

        return true;
    }

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            var db = _redis.GetDatabase();
            await db.PingAsync();
            _consecutiveFailures = 0;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis health check failed");
            return false;
        }
    }

    public async Task<UserDisplayInfo?> GetUserDisplayAsync(int userId)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis for user {UserId}", userId);
            return null;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = $"user-display:{userId}";
            var hashEntries = await db.HashGetAllAsync(key);

            if (hashEntries.Length == 0)
                return null;

            var info = new UserDisplayInfo
            {
                UserId = userId,
                FirstName = GetHashValue(hashEntries, "firstName"),
                LastName = GetHashValue(hashEntries, "lastName"),
                Email = GetHashValue(hashEntries, "email"),
                IsActive = bool.Parse(GetHashValue(hashEntries, "isActive") ?? "false"),
                UpdatedAt = DateTime.Parse(GetHashValue(hashEntries, "updatedAt") ?? DateTime.UtcNow.ToString("O"))
            };

            _consecutiveFailures = 0;
            return info;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error getting user {UserId} from cache", userId);
            IncrementFailureCount();
            return null;
        }
    }

    public async Task<Dictionary<int, UserDisplayInfo>> GetUsersDisplayAsync(IEnumerable<int> userIds)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis bulk user fetch");
            return new Dictionary<int, UserDisplayInfo>();
        }

        try
        {
            var db = _redis.GetDatabase();
            var result = new Dictionary<int, UserDisplayInfo>();

            foreach (var userId in userIds)
            {
                var key = $"user-display:{userId}";
                var hashEntries = await db.HashGetAllAsync(key);

                if (hashEntries.Length > 0)
                {
                    var info = new UserDisplayInfo
                    {
                        UserId = userId,
                        FirstName = GetHashValue(hashEntries, "firstName"),
                        LastName = GetHashValue(hashEntries, "lastName"),
                        Email = GetHashValue(hashEntries, "email"),
                        IsActive = bool.Parse(GetHashValue(hashEntries, "isActive") ?? "false"),
                        UpdatedAt = DateTime.Parse(GetHashValue(hashEntries, "updatedAt") ?? DateTime.UtcNow.ToString("O"))
                    };
                    result[userId] = info;
                }
            }

            _consecutiveFailures = 0;
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error getting multiple users from cache");
            IncrementFailureCount();
            return new Dictionary<int, UserDisplayInfo>();
        }
    }

    public async Task SetUserDisplayAsync(int userId, UserDisplayInfo info)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis for user {UserId}", userId);
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = $"user-display:{userId}";

            await db.HashSetAsync(key, new HashEntry[]
            {
                new("firstName", info.FirstName),
                new("lastName", info.LastName),
                new("email", info.Email),
                new("displayName", info.DisplayName),
                new("isActive", info.IsActive.ToString()),
                new("updatedAt", info.UpdatedAt.ToString("O"))
            });

            _consecutiveFailures = 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error setting user {UserId} in cache", userId);
            IncrementFailureCount();
        }
    }

    public async Task RemoveUserDisplayAsync(int userId)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis for user {UserId}", userId);
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = $"user-display:{userId}";
            await db.KeyDeleteAsync(key);
            _consecutiveFailures = 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error removing user {UserId} from cache", userId);
            IncrementFailureCount();
        }
    }

    public async Task<RoleDisplayInfo?> GetRoleDisplayAsync(int roleId)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis for role {RoleId}", roleId);
            return null;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = $"role-display:{roleId}";
            var hashEntries = await db.HashGetAllAsync(key);

            if (hashEntries.Length == 0)
                return null;

            var info = new RoleDisplayInfo
            {
                RoleId = roleId,
                RoleName = GetHashValue(hashEntries, "roleName"),
                DisplayName = GetHashValue(hashEntries, "displayName"),
                IsActive = bool.Parse(GetHashValue(hashEntries, "isActive") ?? "false"),
                UpdatedAt = DateTime.Parse(GetHashValue(hashEntries, "updatedAt") ?? DateTime.UtcNow.ToString("O"))
            };

            _consecutiveFailures = 0;
            return info;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error getting role {RoleId} from cache", roleId);
            IncrementFailureCount();
            return null;
        }
    }

    public async Task<Dictionary<int, RoleDisplayInfo>> GetRolesDisplayAsync(IEnumerable<int> roleIds)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis bulk role fetch");
            return new Dictionary<int, RoleDisplayInfo>();
        }

        try
        {
            var db = _redis.GetDatabase();
            var result = new Dictionary<int, RoleDisplayInfo>();

            foreach (var roleId in roleIds)
            {
                var key = $"role-display:{roleId}";
                var hashEntries = await db.HashGetAllAsync(key);

                if (hashEntries.Length > 0)
                {
                    var info = new RoleDisplayInfo
                    {
                        RoleId = roleId,
                        RoleName = GetHashValue(hashEntries, "roleName"),
                        DisplayName = GetHashValue(hashEntries, "displayName"),
                        IsActive = bool.Parse(GetHashValue(hashEntries, "isActive") ?? "false"),
                        UpdatedAt = DateTime.Parse(GetHashValue(hashEntries, "updatedAt") ?? DateTime.UtcNow.ToString("O"))
                    };
                    result[roleId] = info;
                }
            }

            _consecutiveFailures = 0;
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error getting multiple roles from cache");
            IncrementFailureCount();
            return new Dictionary<int, RoleDisplayInfo>();
        }
    }

    public async Task SetRoleDisplayAsync(int roleId, RoleDisplayInfo info)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis for role {RoleId}", roleId);
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = $"role-display:{roleId}";

            await db.HashSetAsync(key, new HashEntry[]
            {
                new("roleName", info.RoleName),
                new("displayName", info.DisplayName),
                new("isActive", info.IsActive.ToString()),
                new("updatedAt", info.UpdatedAt.ToString("O"))
            });

            _consecutiveFailures = 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error setting role {RoleId} in cache", roleId);
            IncrementFailureCount();
        }
    }

    public async Task RemoveRoleDisplayAsync(int roleId)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping Redis for role {RoleId}", roleId);
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = $"role-display:{roleId}";
            await db.KeyDeleteAsync(key);
            _consecutiveFailures = 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error removing role {RoleId} from cache", roleId);
            IncrementFailureCount();
        }
    }

    public async Task SeedUsersAsync(IEnumerable<UserDisplayInfo> users)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping seed");
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            foreach (var user in users)
            {
                var key = $"user-display:{user.UserId}";
                await db.HashSetAsync(key, new HashEntry[]
                {
                    new("firstName", user.FirstName),
                    new("lastName", user.LastName),
                    new("email", user.Email),
                    new("displayName", user.DisplayName),
                    new("isActive", user.IsActive.ToString()),
                    new("updatedAt", user.UpdatedAt.ToString("O"))
                });
            }

            _logger.LogInformation("Seeded {Count} users into cache", users.Count());
            _consecutiveFailures = 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error seeding users into cache");
            IncrementFailureCount();
        }
    }

    public async Task SeedRolesAsync(IEnumerable<RoleDisplayInfo> roles)
    {
        if (IsCircuitOpen())
        {
            _logger.LogWarning("Circuit open, skipping seed");
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            foreach (var role in roles)
            {
                var key = $"role-display:{role.RoleId}";
                await db.HashSetAsync(key, new HashEntry[]
                {
                    new("roleName", role.RoleName),
                    new("displayName", role.DisplayName),
                    new("isActive", role.IsActive.ToString()),
                    new("updatedAt", role.UpdatedAt.ToString("O"))
                });
            }

            _logger.LogInformation("Seeded {Count} roles into cache", roles.Count());
            _consecutiveFailures = 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error seeding roles into cache");
            IncrementFailureCount();
        }
    }

    private string GetHashValue(HashEntry[] entries, string fieldName)
    {
        var entry = entries.FirstOrDefault(e => e.Name == fieldName);
        return entry.Value.ToString();
    }

    private void IncrementFailureCount()
    {
        _consecutiveFailures++;
        if (_consecutiveFailures >= FailureThreshold)
        {
            _circuitOpenedAt = DateTime.UtcNow;
            _logger.LogError("Circuit breaker opened after {Count} failures", _consecutiveFailures);
        }
    }
}
