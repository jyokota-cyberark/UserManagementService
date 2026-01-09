using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IJwtService _jwtService;
    private readonly IPasswordService _passwordService;
    private readonly IMfaService _mfaService;
    private readonly IEmailService _emailService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        ApplicationDbContext context,
        IJwtService jwtService,
        IPasswordService passwordService,
        IMfaService mfaService,
        IEmailService emailService,
        ILogger<AuthController> logger)
    {
        _context = context;
        _jwtService = jwtService;
        _passwordService = passwordService;
        _mfaService = mfaService;
        _emailService = emailService;
        _logger = logger;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        // Check if username already exists
        if (await _context.Users.AnyAsync(u => u.Username == request.Username))
        {
            return BadRequest(new { error = "Username already taken" });
        }

        // Check if email already exists
        if (await _context.Users.AnyAsync(u => u.Email == request.Email))
        {
            return BadRequest(new { error = "Email already registered" });
        }

        // Validate username format (lowercase alphanumeric with ., _, -)
        if (!System.Text.RegularExpressions.Regex.IsMatch(request.Username, @"^[a-z0-9._-]+$"))
        {
            return BadRequest(new { error = "Username must be lowercase alphanumeric and can only contain '.', '_', or '-' characters" });
        }

        // Validate security questions
        if (!_mfaService.ValidateQuestionSetup(request.SecurityQuestions))
        {
            return BadRequest(new { error = "Invalid security questions. Must provide exactly 3 unique questions with answers." });
        }

        try
        {
            // Create user
            var user = new User
            {
                FirstName = request.FirstName,
                LastName = request.LastName,
                Username = request.Username.ToLower(), // Ensure lowercase
                Email = request.Email,
                PhoneNumber = request.PhoneNumber,
                Department = request.Department,
                JobTitle = request.JobTitle,
                DateOfBirth = request.DateOfBirth,
                PasswordHash = _passwordService.HashPassword(request.Password),
                SecurityStamp = _passwordService.GenerateSecurityStamp(),
                EmailConfirmed = false,
                MfaEnabled = true,
                LockoutEnabled = true,
                IsActive = true,
                CreatedDate = DateTime.UtcNow,
                UpdatedDate = DateTime.UtcNow
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            // Setup security questions
            await _mfaService.SetupSecurityQuestionsAsync(user.Id, request.SecurityQuestions);

            // Assign AllUsers role
            var allUsersRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.AllUsers);
            if (allUsersRole != null)
            {
                var userRole = new UserRole
                {
                    UserId = user.Id,
                    RoleId = allUsersRole.Id,
                    AssignedAt = DateTime.UtcNow
                };
                _context.UserRoles.Add(userRole);
                await _context.SaveChangesAsync();
            }

            // Generate email verification code
            var verificationCode = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpper();
            user.SecurityStamp = verificationCode; // Temporarily store in SecurityStamp
            await _context.SaveChangesAsync();

            // Send verification email
            await _emailService.SendEmailVerificationAsync(user.Email, verificationCode);

            _logger.LogInformation("User {Email} registered successfully", user.Email);

            return Ok(new
            {
                message = "Registration successful. Please check your email for verification code.",
                userId = user.Id,
                email = user.Email
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error registering user {Email}", request.Email);
            return StatusCode(500, new { error = "An error occurred during registration" });
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            // Find user by username
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Username == request.Username.ToLower());

            if (user == null || !_passwordService.VerifyPassword(request.Password, user.PasswordHash ?? ""))
            {
                _logger.LogWarning("Failed login attempt for {Username}", request.Username);
                return Unauthorized(new { error = "Invalid username or password" });
            }

            // Check if account is locked
            if (user.LockoutEnd.HasValue && user.LockoutEnd > DateTime.UtcNow)
            {
                return Unauthorized(new { error = "Account is locked. Please try again later." });
            }

            // Check if account is active
            if (!user.IsActive)
            {
                return Unauthorized(new { error = "Account is inactive" });
            }

            // If MFA is enabled, require security questions
            if (user.MfaEnabled)
            {
                if (request.SecurityAnswers == null || request.SecurityAnswers.Count != 3)
                {
                    // Return question types for client
                    var questionTypes = await _mfaService.GetUserQuestionTypesAsync(user.Id);
                    return Ok(new
                    {
                        mfaRequired = true,
                        questionTypes,
                        questionTexts = questionTypes.ToDictionary(
                            qt => qt,
                            qt => SecurityQuestionTypes.QuestionTexts.GetValueOrDefault(qt, "Unknown question")
                        )
                    });
                }

                // Verify security answers
                if (!await _mfaService.VerifySecurityAnswersAsync(user.Id, request.SecurityAnswers))
                {
                    user.AccessFailedCount++;
                    if (user.AccessFailedCount >= 5)
                    {
                        user.LockoutEnd = DateTime.UtcNow.AddMinutes(15);
                    }
                    await _context.SaveChangesAsync();

                    return Unauthorized(new { error = "Incorrect security answers" });
                }
            }

            // Reset failed access count
            user.AccessFailedCount = 0;
            user.UpdatedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            // Get user roles
            var roles = await _context.UserRoles
                .Where(ur => ur.UserId == user.Id)
                .Join(_context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.RoleName)
                .ToListAsync();

            // Generate tokens
            var accessToken = _jwtService.GenerateAccessToken(user, roles);
            var refreshToken = _jwtService.GenerateRefreshToken(user.Id, HttpContext.Connection.RemoteIpAddress?.ToString());

            // Save refresh token
            _context.RefreshTokens.Add(refreshToken);
            await _context.SaveChangesAsync();

            _logger.LogInformation("User {Email} logged in successfully", user.Email);

            return Ok(new
            {
                accessToken,
                refreshToken = refreshToken.Token,
                expiresAt = refreshToken.ExpiresAt,
                user = new
                {
                    id = user.Id,
                    email = user.Email,
                    name = user.FullName,
                    roles
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during login for {Username}", request.Username);
            return StatusCode(500, new { error = "An error occurred during login" });
        }
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return BadRequest(new { error = "Refresh token is required" });
        }

        try
        {
            // Find refresh token
            var refreshToken = await _context.RefreshTokens
                .Include(rt => rt.User)
                .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken);

            if (refreshToken == null || !refreshToken.IsActive)
            {
                return Unauthorized(new { error = "Invalid or expired refresh token" });
            }

            var user = refreshToken.User;

            // Get user roles
            var roles = await _context.UserRoles
                .Where(ur => ur.UserId == user.Id)
                .Join(_context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.RoleName)
                .ToListAsync();

            // Generate new tokens
            var newAccessToken = _jwtService.GenerateAccessToken(user, roles);
            var newRefreshToken = _jwtService.GenerateRefreshToken(user.Id, HttpContext.Connection.RemoteIpAddress?.ToString());

            // Revoke old refresh token
            refreshToken.RevokedAt = DateTime.UtcNow;
            refreshToken.RevokedByIp = HttpContext.Connection.RemoteIpAddress?.ToString();
            refreshToken.ReplacedByToken = newRefreshToken.Token;

            // Save new refresh token
            _context.RefreshTokens.Add(newRefreshToken);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                accessToken = newAccessToken,
                refreshToken = newRefreshToken.Token,
                expiresAt = newRefreshToken.ExpiresAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error refreshing token");
            return StatusCode(500, new { error = "An error occurred while refreshing token" });
        }
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return BadRequest(new { error = "Refresh token is required" });
        }

        try
        {
            var refreshToken = await _context.RefreshTokens
                .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken);

            if (refreshToken != null && refreshToken.IsActive)
            {
                refreshToken.RevokedAt = DateTime.UtcNow;
                refreshToken.RevokedByIp = HttpContext.Connection.RemoteIpAddress?.ToString();
                await _context.SaveChangesAsync();
            }

            return Ok(new { message = "Logged out successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during logout");
            return StatusCode(500, new { error = "An error occurred during logout" });
        }
    }

    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);

            if (user == null)
            {
                return NotFound(new { error = "User not found" });
            }

            if (user.EmailConfirmed)
            {
                return Ok(new { message = "Email already verified" });
            }

            // Verify the code matches (stored temporarily in SecurityStamp)
            if (user.SecurityStamp != request.VerificationCode)
            {
                return BadRequest(new { error = "Invalid verification code" });
            }

            user.EmailConfirmed = true;
            user.SecurityStamp = _passwordService.GenerateSecurityStamp(); // Generate new security stamp
            await _context.SaveChangesAsync();

            _logger.LogInformation("User {Email} verified email successfully", user.Email);

            return Ok(new { message = "Email verified successfully. You can now login." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error verifying email for {Email}", request.Email);
            return StatusCode(500, new { error = "An error occurred during email verification" });
        }
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Username == request.Username.ToLower());

            if (user == null)
            {
                // Don't reveal if user exists or not (security best practice)
                return Ok(new { message = "If the username exists, a password reset link has been sent." });
            }

            // Generate password reset token (valid for 1 hour)
            var resetToken = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            user.SecurityStamp = $"RESET:{resetToken}:{DateTime.UtcNow.AddHours(1):O}";
            await _context.SaveChangesAsync();

            // Send password reset email
            await _emailService.SendPasswordResetAsync(user.Email, resetToken);

            _logger.LogInformation("Password reset requested for {Username}", user.Username);

            return Ok(new { message = "If the username exists, a password reset link has been sent." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing forgot password for {Username}", request.Username);
            return StatusCode(500, new { error = "An error occurred processing your request" });
        }
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            // Find user by reset token stored in SecurityStamp
            var users = await _context.Users
                .Where(u => u.SecurityStamp != null && u.SecurityStamp.StartsWith("RESET:"))
                .ToListAsync();

            User? user = null;
            foreach (var u in users)
            {
                var parts = u.SecurityStamp!.Split(':');
                if (parts.Length == 3 && parts[1] == request.ResetToken)
                {
                    user = u;
                    break;
                }
            }

            if (user == null)
            {
                return BadRequest(new { error = "Invalid reset token" });
            }

            var tokenParts = user.SecurityStamp!.Split(':');
            var expiryString = tokenParts[2];

            if (DateTime.TryParse(expiryString, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime expiry))
            {
                if (expiry < DateTime.UtcNow)
                {
                    return BadRequest(new { error = "Reset token has expired" });
                }
            }
            else
            {
                return BadRequest(new { error = "Invalid reset token" });
            }

            // Update password
            user.PasswordHash = _passwordService.HashPassword(request.NewPassword);
            user.SecurityStamp = _passwordService.GenerateSecurityStamp();
            user.AccessFailedCount = 0; // Reset failed login attempts
            user.LockoutEnd = null; // Remove any lockout

            // Revoke all refresh tokens for security
            var refreshTokens = await _context.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
                .ToListAsync();

            foreach (var token in refreshTokens)
            {
                token.RevokedAt = DateTime.UtcNow;
                token.RevokedByIp = "PasswordReset";
            }

            await _context.SaveChangesAsync();

            // Send security alert
            await _emailService.SendSecurityAlertAsync(user.Email, "Your password was recently changed. If you did not make this change, please contact support immediately.");

            _logger.LogInformation("Password reset successfully for {Email}", user.Email);

            return Ok(new { message = "Password reset successfully. You can now login with your new password." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resetting password");
            return StatusCode(500, new { error = "An error occurred while resetting password" });
        }
    }

    [HttpGet("validate")]
    public async Task<IActionResult> ValidateToken([FromQuery] string token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return BadRequest(new { error = "Token is required" });
        }

        try
        {
            // Validate JWT token
            var principal = _jwtService.ValidateToken(token);
            if (principal == null)
            {
                return Unauthorized(new { error = "Invalid or expired token" });
            }

            // Extract user ID from token
            var userIdClaim = principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out int userId))
            {
                return Unauthorized(new { error = "Invalid token claims" });
            }

            // Get user info with roles - use explicit join to ensure roles are loaded
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
            {
                return Unauthorized(new { error = "User not found" });
            }

            // Get user roles explicitly
            var roles = await _context.UserRoles
                .Where(ur => ur.UserId == userId)
                .Include(ur => ur.Role)
                .Select(ur => ur.Role.RoleName)
                .ToListAsync();

            // Return user info
            var userInfo = new
            {
                id = user.Id,
                email = user.Email,
                fullName = user.FullName,
                roles = roles
            };

            return Ok(userInfo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating token");
            return StatusCode(500, new { error = "An error occurred while validating token" });
        }
    }

    /// <summary>
    /// Endpoint for other services to call to sign out a user
    /// This clears the user's session on this service during centralized logout
    /// </summary>
    [HttpGet("SignOut")]
    [AllowAnonymous]
    public IActionResult SignOut(string userId)
    {
        try
        {
            _logger.LogInformation("SignOut request received for user {UserId}", userId);
            // In a real system, you would invalidate any tokens or sessions associated with this user
            // For now, we just log it - the actual session invalidation happens via cookie expiration
            return Ok(new { message = "Sign out processed", userId = userId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing SignOut for user {UserId}", userId);
            return StatusCode(500, new { error = "An error occurred while processing sign out" });
        }
    }
}

public class RegisterRequest
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Department { get; set; }
    public string? JobTitle { get; set; }
    public DateTime DateOfBirth { get; set; }
    public List<SecurityQuestionSetup> SecurityQuestions { get; set; } = new();
}

public class LoginRequest
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public List<SecurityQuestionAnswer>? SecurityAnswers { get; set; }
}

public class RefreshTokenRequest
{
    public string RefreshToken { get; set; } = string.Empty;
}

public class LogoutRequest
{
    public string RefreshToken { get; set; } = string.Empty;
}

public class VerifyEmailRequest
{
    public string Email { get; set; } = string.Empty;
    public string VerificationCode { get; set; } = string.Empty;
}

public class ForgotPasswordRequest
{
    public string Username { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    public string ResetToken { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}
