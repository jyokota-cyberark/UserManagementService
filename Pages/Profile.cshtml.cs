using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services;
using System.Security.Claims;
using System.Security.Cryptography;

namespace UserManagementService.Pages;

[Authorize]
public class ProfileModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly IEmailService _emailService;
    private readonly ILogger<ProfileModel> _logger;

    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public List<string> UserRoles { get; set; } = new();
    public DateTime CreatedDate { get; set; }
    public bool EmailConfirmed { get; set; }

    public string? Question1 { get; set; }
    public string? Question2 { get; set; }
    public string? Question3 { get; set; }

    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public ProfileModel(
        ApplicationDbContext context,
        IPasswordService passwordService,
        IEmailService emailService,
        ILogger<ProfileModel> logger)
    {
        _context = context;
        _passwordService = passwordService;
        _emailService = emailService;
        _logger = logger;
    }

    public async Task OnGetAsync()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            return;
        }

        var user = await _context.Users
            .Include(u => u.SecurityQuestions)
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user == null)
        {
            return;
        }

        UserName = user.FullName;
        Email = user.Email;
        FullName = user.FullName;
        CreatedDate = user.CreatedDate;
        EmailConfirmed = user.EmailConfirmed;
        UserRoles = user.UserRoles.Select(ur => ur.Role.RoleName).ToList();

        // Load existing security questions
        var questions = user.SecurityQuestions.OrderBy(sq => sq.Id).ToList();
        if (questions.Count >= 1) Question1 = questions[0].QuestionType;
        if (questions.Count >= 2) Question2 = questions[1].QuestionType;
        if (questions.Count >= 3) Question3 = questions[2].QuestionType;
    }

    public async Task<IActionResult> OnPostChangePasswordAsync(string currentPassword, string newPassword, string confirmPassword)
    {
        await OnGetAsync();

        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
        {
            ErrorMessage = "Current password and new password are required.";
            return Page();
        }

        if (newPassword != confirmPassword)
        {
            ErrorMessage = "New password and confirmation do not match.";
            return Page();
        }

        if (newPassword.Length < 8)
        {
            ErrorMessage = "Password must be at least 8 characters long.";
            return Page();
        }

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            ErrorMessage = "User not found.";
            return Page();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user == null)
        {
            ErrorMessage = "User not found.";
            return Page();
        }

        // Verify current password
        if (!_passwordService.VerifyPassword(currentPassword, user.PasswordHash ?? ""))
        {
            ErrorMessage = "Current password is incorrect.";
            return Page();
        }

        // Update password
        user.PasswordHash = _passwordService.HashPassword(newPassword);
        user.SecurityStamp = _passwordService.GenerateSecurityStamp();
        user.UpdatedDate = DateTime.UtcNow;

        // Revoke all refresh tokens for security
        var refreshTokens = await _context.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null)
            .ToListAsync();

        foreach (var token in refreshTokens)
        {
            token.RevokedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();

        _logger.LogInformation("User {UserId} changed password", userId);

        SuccessMessage = "Password changed successfully. All sessions have been invalidated.";
        return Page();
    }

    public async Task<IActionResult> OnPostUpdateMFAAsync(
        string question1, string answer1,
        string question2, string answer2,
        string question3, string answer3)
    {
        await OnGetAsync();

        // Validate all questions are selected
        if (string.IsNullOrEmpty(question1) || string.IsNullOrEmpty(question2) || string.IsNullOrEmpty(question3))
        {
            ErrorMessage = "All three security questions must be selected.";
            return Page();
        }

        // Validate all questions are different
        if (question1 == question2 || question1 == question3 || question2 == question3)
        {
            ErrorMessage = "All security questions must be different.";
            return Page();
        }

        // Validate answers are provided
        if (string.IsNullOrEmpty(answer1) || string.IsNullOrEmpty(answer2) || string.IsNullOrEmpty(answer3))
        {
            ErrorMessage = "All security question answers must be provided.";
            return Page();
        }

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            ErrorMessage = "User not found.";
            return Page();
        }

        var user = await _context.Users
            .Include(u => u.SecurityQuestions)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user == null)
        {
            ErrorMessage = "User not found.";
            return Page();
        }

        // Remove existing security questions
        _context.UserSecurityQuestions.RemoveRange(user.SecurityQuestions);

        // Add new security questions
        user.SecurityQuestions.Add(new Models.UserSecurityQuestion
        {
            UserId = userId,
            QuestionType = question1,
            AnswerHash = _passwordService.HashPassword(answer1.Trim().ToLower())
        });

        user.SecurityQuestions.Add(new Models.UserSecurityQuestion
        {
            UserId = userId,
            QuestionType = question2,
            AnswerHash = _passwordService.HashPassword(answer2.Trim().ToLower())
        });

        user.SecurityQuestions.Add(new Models.UserSecurityQuestion
        {
            UserId = userId,
            QuestionType = question3,
            AnswerHash = _passwordService.HashPassword(answer3.Trim().ToLower())
        });

        user.UpdatedDate = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("User {UserId} updated security questions", userId);

        SuccessMessage = "Security questions updated successfully.";

        // Reload the data to show updated questions
        await OnGetAsync();

        return Page();
    }

    public async Task<IActionResult> OnPostRequestPasswordResetAsync()
    {
        await OnGetAsync();

        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            ErrorMessage = "User not found.";
            return Page();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user == null)
        {
            ErrorMessage = "User not found.";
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

        _logger.LogInformation("Password reset requested for logged-in user {Email} ({UserId}). Token expires at {ExpiresAt} (UTC). Reset URL: {ResetUrl}", 
            user.Email, userId, expiresAt, resetUrl);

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
        SuccessMessage = $"Password reset link has been sent to {user.Email}. " +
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
