using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using UserManagementService.Services.Cache;

namespace UserManagementService.Services.Authentication;

/// <summary>
/// Custom JWT validation to check token blacklist
/// Extends default JWT validation to reject blacklisted tokens
/// </summary>
public class TokenValidationService
{
    private readonly ITokenBlacklistService _blacklistService;
    private readonly ILogger<TokenValidationService> _logger;

    public TokenValidationService(ITokenBlacklistService blacklistService, ILogger<TokenValidationService> logger)
    {
        _blacklistService = blacklistService;
        _logger = logger;
    }

    /// <summary>
    /// Validate token is not blacklisted
    /// </summary>
    public async Task ValidateTokenAsync(TokenValidatedContext context)
    {
        try
        {
            var token = context.SecurityToken as System.IdentityModel.Tokens.Jwt.JwtSecurityToken;
            if (token == null)
            {
                _logger.LogWarning("Token is not a JWT token");
                context.Fail("Invalid token type");
                return;
            }

            // Get the raw token from the request
            var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
            if (string.IsNullOrEmpty(authHeader) || !authHeader.StartsWith("Bearer "))
            {
                _logger.LogWarning("No bearer token found in authorization header");
                context.Fail("No bearer token found");
                return;
            }

            var tokenString = authHeader.Substring("Bearer ".Length).Trim();

            // Check if token is blacklisted
            bool isBlacklisted = await _blacklistService.IsTokenBlacklistedAsync(tokenString);
            if (isBlacklisted)
            {
                _logger.LogInformation("Blacklisted token attempted for user {UserId}", token.Subject);
                context.Fail("Token has been revoked");
                return;
            }

            _logger.LogDebug("Token validated successfully for user {UserId}", token.Subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating token blacklist status");
            // Don't fail authentication if blacklist check fails - let it pass through
            // This prevents complete authentication failure if cache is down
        }
    }
}
