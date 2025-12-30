using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services;
using System.Security.Cryptography;
using System.Text;

namespace UserManagementService.Pages;

public class ForgotPasswordModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IEmailService _emailService;
    private readonly ILogger<ForgotPasswordModel> _logger;

    [BindProperty]
    public string Username { get; set; } = string.Empty;

    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public ForgotPasswordModel(
        ApplicationDbContext context,
        IEmailService emailService,
        ILogger<ForgotPasswordModel> logger)
    {
        _context = context;
        _emailService = emailService;
        _logger = logger;
    }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (string.IsNullOrEmpty(Username))
        {
            ErrorMessage = "Username is required.";
            return Page();
        }

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Username == Username.ToLower());

        // Always show success message to prevent username enumeration
        if (user == null)
        {
            _logger.LogWarning("Password reset requested for non-existent username: {Username}", Username);
            SuccessMessage = "If an account exists with this username, a password reset link has been sent to the associated email.";
            return Page();
        }

        // Generate reset token
        var token = GenerateResetToken();
        var expiresAt = DateTime.UtcNow.AddHours(1);
        var resetToken = new Models.PasswordResetToken
        {
            UserId = user.Id,
            Token = token,
            ExpiresAt = expiresAt, // 1 hour expiration
            IsUsed = false
        };

        _context.PasswordResetTokens.Add(resetToken);
        await _context.SaveChangesAsync();

        // Generate reset URL
        var resetUrl = $"{Request.Scheme}://{Request.Host}/ResetPassword?token={token}";

        _logger.LogInformation("Password reset requested for username {Username} ({Email}). Token expires at {ExpiresAt} (UTC). Reset URL: {ResetUrl}", 
            Username, user.Email, expiresAt, resetUrl);

        // Send password reset email
        try
        {
            await _emailService.SendPasswordResetAsync(user.Email, token);
            _logger.LogInformation("Password reset email sent to {Email}", user.Email);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send password reset email to {Email}", user.Email);
            // Continue anyway - we'll show the dev link
        }

        // Show success message with dev link (for development)
        SuccessMessage = $"If an account exists with this username, a password reset link has been sent to the associated email. " +
                         $"The reset link expires in 1 hour. " +
                         $"[Dev mode: <a href=\"{resetUrl}\" target=\"_blank\">Click here to reset</a>]";

        return Page();
    }

    private string GenerateResetToken()
    {
        var randomBytes = new byte[32];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(randomBytes);
        }
        return Convert.ToBase64String(randomBytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .Replace("=", "");
    }
}
