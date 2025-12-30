using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using UserManagementService.Services;

namespace UserManagementService.Pages;

[AllowAnonymous]
[IgnoreAntiforgeryToken]
public class LogoutModel : PageModel
{
    private readonly ILogger<LogoutModel> _logger;
    private readonly ILogoutService _logoutService;

    public LogoutModel(ILogger<LogoutModel> logger, ILogoutService logoutService)
    {
        _logger = logger;
        _logoutService = logoutService;
    }

    public async Task<IActionResult> OnGetAsync(string? returnUrl = null, string? state = null)
    {
        // If not authenticated, redirect to login WITHOUT ReturnUrl to prevent loops
        if (User.Identity?.IsAuthenticated != true)
        {
            _logger.LogInformation("Logout requested but user not authenticated, redirecting to Login");
            // Don't pass returnUrl to prevent infinite loops (user accessing /Logout when not logged in)
            return RedirectToPage("/Login");
        }

        var userName = User.Identity?.Name ?? "Unknown";
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? userName;

        _logger.LogInformation("Logout initiated for user {UserId}. ReturnUrl: {ReturnUrl}, State: {State}", 
            userId, returnUrl ?? "null", state ?? "null");

        // Notify all other services to sign out this user (with short timeout)
        await _logoutService.InvalidateSessionAcrossAllServicesAsync(userId);

        // Sign out from UserManagementService
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        _logger.LogInformation("User {UserId} logged out and session invalidated across all services", userId);

        // Build login URL with returnUrl and state to redirect back after re-login
        var loginUrl = "/Login";
        if (!string.IsNullOrEmpty(returnUrl))
        {
            loginUrl += $"?returnUrl={Uri.EscapeDataString(returnUrl)}";
            if (!string.IsNullOrEmpty(state))
            {
                loginUrl += $"&state={Uri.EscapeDataString(state)}";
            }
        }

        _logger.LogInformation("Redirecting to login: {LoginUrl}", loginUrl);
        
        return Redirect(loginUrl);
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null, string? state = null)
    {
        // Same logic as OnGetAsync - handle POST from logout button
        return await OnGetAsync(returnUrl, state);
    }
}
