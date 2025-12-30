using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class ResetPasswordModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly ILogger<ResetPasswordModel> _logger;

    [BindProperty(SupportsGet = true)]
    public string Token { get; set; } = string.Empty;

    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public ResetPasswordModel(
        ApplicationDbContext context,
        IPasswordService passwordService,
        ILogger<ResetPasswordModel> logger)
    {
        _context = context;
        _passwordService = passwordService;
        _logger = logger;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (string.IsNullOrEmpty(Token))
        {
            ErrorMessage = "Invalid reset link. Please request a new password reset.";
            return Page();
        }

        var resetToken = await _context.PasswordResetTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == Token);

        if (resetToken == null)
        {
            ErrorMessage = "Invalid or expired reset link. Please request a new password reset.";
            return Page();
        }

        if (resetToken.IsUsed)
        {
            ErrorMessage = "This reset link has already been used. Please request a new password reset.";
            return Page();
        }

        // Check expiration with better logging
        // Ensure we're comparing UTC times - PostgreSQL stores as UTC but EF might read as local
        var now = DateTime.UtcNow;
        var expiresAt = resetToken.ExpiresAt;
        
        // If ExpiresAt has Kind.Unspecified or Kind.Local, convert to UTC
        if (expiresAt.Kind != DateTimeKind.Utc)
        {
            expiresAt = expiresAt.ToUniversalTime();
        }
        
        _logger.LogInformation("Checking token expiration. Current UTC time: {Now}, Token expires at: {ExpiresAt} (Kind: {Kind}), Difference: {Difference} minutes",
            now, expiresAt, expiresAt.Kind, (expiresAt - now).TotalMinutes);

        if (expiresAt < now)
        {
            var expiredMinutes = (now - expiresAt).TotalMinutes;
            _logger.LogWarning("Reset token expired. Token expired {ExpiredMinutes} minutes ago. ExpiresAt: {ExpiresAt} (Kind: {Kind}), Now: {Now}",
                expiredMinutes, expiresAt, expiresAt.Kind, now);
            ErrorMessage = $"This reset link has expired. Please request a new password reset.";
            return Page();
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string newPassword, string confirmPassword)
    {
        if (string.IsNullOrEmpty(Token))
        {
            ErrorMessage = "Invalid reset link.";
            return Page();
        }

        if (string.IsNullOrEmpty(newPassword) || string.IsNullOrEmpty(confirmPassword))
        {
            ErrorMessage = "Both password fields are required.";
            return Page();
        }

        if (newPassword != confirmPassword)
        {
            ErrorMessage = "Passwords do not match.";
            return Page();
        }

        if (newPassword.Length < 8)
        {
            ErrorMessage = "Password must be at least 8 characters long.";
            return Page();
        }

        var resetToken = await _context.PasswordResetTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == Token);

        if (resetToken == null)
        {
            ErrorMessage = "Invalid or expired reset link.";
            return Page();
        }

        if (resetToken.IsUsed)
        {
            ErrorMessage = "This reset link has already been used.";
            return Page();
        }

        // Check expiration with better logging
        // Ensure we're comparing UTC times - PostgreSQL stores as UTC but EF might read as local
        var now = DateTime.UtcNow;
        var expiresAt = resetToken.ExpiresAt;
        
        // If ExpiresAt has Kind.Unspecified or Kind.Local, convert to UTC
        if (expiresAt.Kind != DateTimeKind.Utc)
        {
            expiresAt = expiresAt.ToUniversalTime();
        }
        
        _logger.LogInformation("Checking token expiration on POST. Current UTC time: {Now}, Token expires at: {ExpiresAt} (Kind: {Kind}), Difference: {Difference} minutes",
            now, expiresAt, expiresAt.Kind, (expiresAt - now).TotalMinutes);

        if (expiresAt < now)
        {
            var expiredMinutes = (now - expiresAt).TotalMinutes;
            _logger.LogWarning("Reset token expired on POST. Token expired {ExpiredMinutes} minutes ago. ExpiresAt: {ExpiresAt} (Kind: {Kind}), Now: {Now}",
                expiredMinutes, expiresAt, expiresAt.Kind, now);
            ErrorMessage = $"This reset link has expired.";
            return Page();
        }

        // Update user password
        var user = resetToken.User;
        user.PasswordHash = _passwordService.HashPassword(newPassword);
        user.SecurityStamp = _passwordService.GenerateSecurityStamp();
        user.UpdatedDate = DateTime.UtcNow;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        // Mark token as used
        resetToken.IsUsed = true;
        resetToken.UsedAt = DateTime.UtcNow;

        // Revoke all refresh tokens for security
        var refreshTokens = await _context.RefreshTokens
            .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
            .ToListAsync();

        foreach (var token in refreshTokens)
        {
            token.RevokedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();

        _logger.LogInformation("User {UserId} ({Email}) reset password successfully", user.Id, user.Email);

        SuccessMessage = "Password reset successfully! You can now login with your new password.";
        return Page();
    }
}
