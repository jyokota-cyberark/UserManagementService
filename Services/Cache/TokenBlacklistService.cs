using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace UserManagementService.Services.Cache;

/// <summary>
/// Service for managing JWT token blacklist/revocation
/// When a user logs out, their tokens are added to a blacklist to invalidate them
/// </summary>
public interface ITokenBlacklistService
{
    /// <summary>
    /// Blacklist a JWT token so it cannot be used for authentication
    /// </summary>
    Task BlacklistTokenAsync(string token);
    
    /// <summary>
    /// Blacklist all tokens for a user (used during logout)
    /// </summary>
    Task BlacklistUserTokensAsync(int userId);
    
    /// <summary>
    /// Check if a token is blacklisted
    /// </summary>
    Task<bool> IsTokenBlacklistedAsync(string token);
    
    /// <summary>
    /// Get the expiration time from a JWT token
    /// </summary>
    DateTime? GetTokenExpiration(string token);
}

/// <summary>
/// Implementation using distributed cache (Redis with in-memory fallback)
/// </summary>
public class TokenBlacklistService : ITokenBlacklistService
{
    private readonly IDistributedCache _cache;
    private readonly IConnectionMultiplexer? _redisConnection;
    private readonly ILogger<TokenBlacklistService> _logger;
    private const string TOKEN_BLACKLIST_KEY_PREFIX = "blacklist:token:";
    private const string USER_TOKENS_KEY_PREFIX = "blacklist:user:";

    public TokenBlacklistService(
        IDistributedCache cache,
        ILogger<TokenBlacklistService> logger,
        IConnectionMultiplexer? redisConnection = null)
    {
        _cache = cache;
        _logger = logger;
        _redisConnection = redisConnection;
    }

    public async Task BlacklistTokenAsync(string token)
    {
        try
        {
            var expiration = GetTokenExpiration(token);
            if (expiration == null || expiration <= DateTime.UtcNow)
            {
                _logger.LogInformation("Token already expired, skipping blacklist");
                return;
            }

            var tokenHash = ComputeHash(token);
            var key = $"{TOKEN_BLACKLIST_KEY_PREFIX}{tokenHash}";
            
            // Calculate cache duration based on token expiration
            var cacheOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpiration = expiration
            };

            await _cache.SetStringAsync(key, "revoked", cacheOptions);
            _logger.LogInformation("Token blacklisted with expiration {Expiration}", expiration);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error blacklisting token");
            throw;
        }
    }

    public async Task BlacklistUserTokensAsync(int userId)
    {
        try
        {
            _logger.LogInformation("Blacklisting all tokens for user {UserId}", userId);

            // Set a user-level blacklist flag that will invalidate all tokens issued before logout
            var key = $"{USER_TOKENS_KEY_PREFIX}{userId}";
            var cacheOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpiration = DateTime.UtcNow.AddHours(24) // Keep for 24 hours
            };

            await _cache.SetStringAsync(key, DateTime.UtcNow.ToString("O"), cacheOptions);
            _logger.LogInformation("User {UserId} tokens flagged for revocation", userId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error blacklisting user tokens for user {UserId}", userId);
            // Don't throw - continue logout even if blacklist fails
        }
    }

    public async Task<bool> IsTokenBlacklistedAsync(string token)
    {
        try
        {
            // First check if user's all tokens were revoked
            var userId = ExtractUserIdFromToken(token);
            if (userId.HasValue)
            {
                var userKey = $"{USER_TOKENS_KEY_PREFIX}{userId}";
                var revokedAt = await _cache.GetStringAsync(userKey);
                
                if (!string.IsNullOrEmpty(revokedAt) && DateTime.TryParse(revokedAt, out var revokeTime))
                {
                    var issuedAt = GetTokenIssuedAt(token);
                    if (issuedAt.HasValue && issuedAt < revokeTime)
                    {
                        _logger.LogInformation("Token for user {UserId} is blacklisted (user revocation)", userId);
                        return true;
                    }
                }
            }

            // Then check individual token blacklist
            var tokenHash = ComputeHash(token);
            var key = $"{TOKEN_BLACKLIST_KEY_PREFIX}{tokenHash}";
            var cached = await _cache.GetStringAsync(key);
            
            bool isBlacklisted = !string.IsNullOrEmpty(cached);
            if (isBlacklisted)
            {
                _logger.LogInformation("Token is individually blacklisted");
            }
            
            return isBlacklisted;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking token blacklist status");
            // Return false to allow token if blacklist check fails
            // This prevents complete authentication failure if cache is down
            return false;
        }
    }

    public DateTime? GetTokenExpiration(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(token))
                return null;

            var jwtToken = handler.ReadJwtToken(token);
            return jwtToken.ValidTo;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not extract expiration from token");
            return null;
        }
    }

    private int? ExtractUserIdFromToken(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(token))
                return null;

            var jwtToken = handler.ReadJwtToken(token);
            var userIdClaim = jwtToken.Claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.NameIdentifier);
            
            if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int userId))
            {
                return userId;
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private DateTime? GetTokenIssuedAt(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(token))
                return null;

            var jwtToken = handler.ReadJwtToken(token);
            return jwtToken.IssuedAt;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Compute SHA256 hash of token for storage (don't store actual tokens)
    /// </summary>
    private string ComputeHash(string token)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var hashedBytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(token));
            return Convert.ToBase64String(hashedBytes);
        }
    }
}
