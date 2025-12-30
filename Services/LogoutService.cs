using UserManagementService.Services.Cache;

namespace UserManagementService.Services;

/// <summary>
/// Manages centralized logout across all services.
/// When a user logs out from any service, this invalidates their session everywhere.
/// </summary>
public interface ILogoutService
{
    /// <summary>
    /// Invalidates user session across all services
    /// </summary>
    Task InvalidateSessionAcrossAllServicesAsync(string userId);
}

/// <summary>
/// Implementation of centralized logout service
/// </summary>
public class LogoutService : ILogoutService
{
    private readonly ILogger<LogoutService> _logger;
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ITokenBlacklistService _tokenBlacklistService;

    public LogoutService(
        ILogger<LogoutService> logger,
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        ITokenBlacklistService tokenBlacklistService)
    {
        _logger = logger;
        _configuration = configuration;
        _httpClientFactory = httpClientFactory;
        _tokenBlacklistService = tokenBlacklistService;
    }

    public async Task InvalidateSessionAcrossAllServicesAsync(string userId)
    {
        // Blacklist all tokens for this user in JWT token blacklist
        if (int.TryParse(userId, out int userIdInt))
        {
            try
            {
                await _tokenBlacklistService.BlacklistUserTokensAsync(userIdInt);
                _logger.LogInformation("User {UserId} tokens blacklisted", userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error blacklisting tokens for user {UserId}", userId);
                // Continue with service logout even if token blacklist fails
            }
        }

        // Get list of services to notify for logout
        var inventoryServiceUrl = _configuration["ServiceUrls:InventoryService"] ?? "http://localhost:5002";
        var appServiceUrl = _configuration["ServiceUrls:ApplicationService"] ?? "http://localhost:5001";

        var services = new[] 
        { 
            ("InventoryService", inventoryServiceUrl),
            ("ApplicationManagementService", appServiceUrl)
        };

        // Notify each service to invalidate the user's session
        foreach (var (serviceName, serviceUrl) in services)
        {
            try
            {
                var logoutUrl = $"{serviceUrl}/Auth/SignOut?userId={Uri.EscapeDataString(userId)}";
                _logger.LogInformation("Notifying {ServiceName} at {LogoutUrl} to invalidate session for user {UserId}", 
                    serviceName, logoutUrl, userId);

                var httpClient = _httpClientFactory.CreateClient();
                httpClient.Timeout = TimeSpan.FromSeconds(5); // Short timeout to prevent hanging
                var response = await httpClient.GetAsync(logoutUrl);
                
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Failed to invalidate session on {ServiceName}: {StatusCode}", 
                        serviceName, response.StatusCode);
                }
                else
                {
                    _logger.LogInformation("Successfully invalidated session on {ServiceName}", serviceName);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error invalidating session on {ServiceName}", serviceName);
                // Continue with other services even if one fails
            }
        }
    }
}
