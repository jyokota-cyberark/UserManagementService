namespace UserManagementService.Services;

public interface IEmailService
{
    Task SendEmailVerificationAsync(string email, string verificationCode);
    Task SendPasswordResetAsync(string email, string resetToken);
    Task SendSecurityAlertAsync(string email, string message);
}

public class EmailService : IEmailService
{
    private readonly ILogger<EmailService> _logger;
    private readonly IConfiguration _configuration;

    public EmailService(ILogger<EmailService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    public async Task SendEmailVerificationAsync(string email, string verificationCode)
    {
        // In production, integrate with SendGrid, AWS SES, or similar
        _logger.LogInformation("Sending email verification to {Email}", email);
        _logger.LogInformation("Verification code: {Code}", verificationCode);

        // TODO: Implement actual email sending
        await Task.CompletedTask;

        // For now, log the verification link
        var baseUrl = _configuration["App:BaseUrl"] ?? "http://localhost:5003";
        var verificationLink = $"{baseUrl}/verify-email?code={verificationCode}&email={Uri.EscapeDataString(email)}";
        _logger.LogInformation("Verification link: {Link}", verificationLink);
    }

    public async Task SendPasswordResetAsync(string email, string resetToken)
    {
        // In production, integrate with SendGrid, AWS SES, or similar
        _logger.LogInformation("Sending password reset to {Email}", email);

        // TODO: Implement actual email sending
        await Task.CompletedTask;

        // For now, log the reset link
        var baseUrl = _configuration["App:BaseUrl"] ?? "http://localhost:5003";
        var resetLink = $"{baseUrl}/reset-password?token={Uri.EscapeDataString(resetToken)}&email={Uri.EscapeDataString(email)}";
        _logger.LogInformation("Password reset link: {Link}", resetLink);
        _logger.LogInformation("Reset token expires in 1 hour");
    }

    public async Task SendSecurityAlertAsync(string email, string message)
    {
        // In production, integrate with SendGrid, AWS SES, or similar
        _logger.LogInformation("Sending security alert to {Email}: {Message}", email, message);

        // TODO: Implement actual email sending
        await Task.CompletedTask;
    }
}
