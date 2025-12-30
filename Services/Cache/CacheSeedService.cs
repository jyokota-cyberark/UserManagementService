using UserManagementService.Models.Cache;

namespace UserManagementService.Services.Cache;

public class CacheSeedService : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly ILogger<CacheSeedService> _logger;

    public CacheSeedService(
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        ILogger<CacheSeedService> logger)
    {
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Cache seed service starting...");

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var cacheService = scope.ServiceProvider.GetRequiredService<IUserRoleCacheService>();

            // Check if cache is available
            var cacheAvailable = await cacheService.IsAvailableAsync();
            if (!cacheAvailable)
            {
                _logger.LogWarning("Redis unavailable, skipping cache seed");
                return;
            }

            var httpClient = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>().CreateClient();
            var baseUrl = "http://localhost:5003"; // Local API

            // Seed users from local API
            try
            {
                var usersResponse = await httpClient.GetAsync($"{baseUrl}/api/users/display-info");
                if (usersResponse.IsSuccessStatusCode)
                {
                    var users = await usersResponse.Content.ReadFromJsonAsync<List<UserDisplayInfo>>();
                    if (users != null && users.Any())
                    {
                        await cacheService.SeedUsersAsync(users);
                        _logger.LogInformation("Seeded {Count} users into cache", users.Count);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to seed users");
            }

            // Seed roles from local API
            try
            {
                var rolesResponse = await httpClient.GetAsync($"{baseUrl}/api/roles/display-info");
                if (rolesResponse.IsSuccessStatusCode)
                {
                    var roles = await rolesResponse.Content.ReadFromJsonAsync<List<RoleDisplayInfo>>();
                    if (roles != null && roles.Any())
                    {
                        await cacheService.SeedRolesAsync(roles);
                        _logger.LogInformation("Seeded {Count} roles into cache", roles.Count);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to seed roles");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during cache seed");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
