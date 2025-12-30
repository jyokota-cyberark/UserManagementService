using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services;
using UserManagementService.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using AuthenticationCommon;

namespace UserManagementService.Pages;

[IgnoreAntiforgeryToken]
public class LoginModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly IMfaService _mfaService;
    private readonly IJwtService _jwtService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<LoginModel> _logger;

    [BindProperty]
    public string Username { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    [BindProperty]
    public bool RequireMfa { get; set; } = false;

    [BindProperty]
    public string? Question1 { get; set; }

    [BindProperty]
    public string? Answer1 { get; set; }

    [BindProperty]
    public string? Question2 { get; set; }

    [BindProperty]
    public string? Answer2 { get; set; }

    [BindProperty]
    public string? Question3 { get; set; }

    [BindProperty]
    public string? Answer3 { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? State { get; set; }

    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public LoginModel(
        ApplicationDbContext context,
        IPasswordService passwordService,
        IMfaService mfaService,
        IJwtService jwtService,
        IConfiguration configuration,
        ILogger<LoginModel> logger)
    {
        _context = context;
        _passwordService = passwordService;
        _mfaService = mfaService;
        _jwtService = jwtService;
        _configuration = configuration;
        _logger = logger;
    }

    public IActionResult OnGet()
    {
        _logger.LogInformation("Login page accessed. ReturnUrl: {ReturnUrl}, State: {State}", ReturnUrl ?? "null", State ?? "null");
        
        // Check if already authenticated
        if (User.Identity?.IsAuthenticated == true)
        {
            _logger.LogInformation("User already authenticated");
            
            // If there's a ReturnUrl, honor it (user was redirected here from another service)
            if (!string.IsNullOrEmpty(ReturnUrl))
            {
                _logger.LogInformation("Authenticated user has ReturnUrl, honoring redirect: {ReturnUrl}", ReturnUrl);
                
                // Prevent infinite loop - if ReturnUrl points back to login, go to dashboard instead
                if (ReturnUrl.Contains("/Login", StringComparison.OrdinalIgnoreCase) || 
                    ReturnUrl.Contains("/Auth/Login", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("ReturnUrl points to login page, redirecting to dashboard to prevent loop");
                    return RedirectToPage("/Dashboard");
                }
                
                // If it's an absolute URL (cross-service), redirect with token
                if (Uri.IsWellFormedUriString(ReturnUrl, UriKind.Absolute))
                {
                    var roles = User.FindAll(System.Security.Claims.ClaimTypes.Role).Select(c => c.Value).ToList();
                    var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                    
                    if (!string.IsNullOrEmpty(userId) && int.TryParse(userId, out var userIdInt))
                    {
                        var userTask = _context.Users.FirstOrDefaultAsync(u => u.Id == userIdInt);
                        userTask.Wait();
                        var user = userTask.Result;
                        
                        if (user != null)
                        {
                            var token = _jwtService.GenerateAccessToken(user, roles);
                            return this.ExecuteAuthRedirect(ReturnUrl, State, token);
                        }
                    }
                }
            }
            
            // Use common redirect logic
            return this.ExecuteAuthRedirect(ReturnUrl, State);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (string.IsNullOrEmpty(Username) || string.IsNullOrEmpty(Password))
        {
            ErrorMessage = "Username and password are required.";
            return Page();
        }

        var user = await _context.Users
            .Include(u => u.SecurityQuestions)
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Username == Username.ToLower());

        if (user == null)
        {
            ErrorMessage = "Invalid username or password.";
            return Page();
        }

        // Check lockout
        if (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTime.UtcNow)
        {
            var remainingMinutes = (int)(user.LockoutEnd.Value - DateTime.UtcNow).TotalMinutes;
            ErrorMessage = $"Account is locked. Try again in {remainingMinutes} minutes.";
            return Page();
        }

        // Check if we're in MFA verification phase (user is providing security answers)
        bool isMfaVerification = !string.IsNullOrEmpty(Answer1) || !string.IsNullOrEmpty(Answer2) || !string.IsNullOrEmpty(Answer3);

        // If not in MFA verification, verify password first
        if (!isMfaVerification)
        {
            // Verify password
            if (!_passwordService.VerifyPassword(Password, user.PasswordHash ?? ""))
            {
                user.AccessFailedCount++;
                if (user.AccessFailedCount >= 5)
                {
                    user.LockoutEnd = DateTime.UtcNow.AddMinutes(15);
                    ErrorMessage = "Account locked due to multiple failed login attempts. Try again in 15 minutes.";
                }
                else
                {
                    ErrorMessage = $"Invalid username or password. {5 - user.AccessFailedCount} attempts remaining.";
                }

                await _context.SaveChangesAsync();
                return Page();
            }

            // Check if user has security questions set up
            var hasSecurityQuestions = await _mfaService.GetUserQuestionTypesAsync(user.Id);
            
            if (hasSecurityQuestions.Count != 3)
            {
                // User hasn't set up security questions yet - allow login but redirect to setup
                _logger.LogInformation("User {UserId} logging in without security questions setup", user.Id);
                
                // Create authentication cookie
                var securityQuestionsSetupRoles = user.UserRoles.Select(ur => ur.Role.RoleName).ToList();
                await SignInUserAsync(user.Id.ToString(), user.Email, user.FullName, securityQuestionsSetupRoles);
                
                // Redirect to security questions setup page
                return RedirectToPage("/SetupSecurityQuestions", new { returnUrl = ReturnUrl });
            }
            
            // Password verified, now ask for MFA
            RequireMfa = true;
            SuccessMessage = "Password verified. Please answer your security questions.";
            return Page();
        }

        // Verify MFA (security questions)
        var securityAnswers = new List<SecurityQuestionAnswer>
        {
            new SecurityQuestionAnswer { QuestionType = Question1 ?? "", Answer = Answer1 ?? "" },
            new SecurityQuestionAnswer { QuestionType = Question2 ?? "", Answer = Answer2 ?? "" },
            new SecurityQuestionAnswer { QuestionType = Question3 ?? "", Answer = Answer3 ?? "" }
        };

        if (!await _mfaService.VerifySecurityAnswersAsync(user.Id, securityAnswers))
        {
            user.AccessFailedCount++;
            if (user.AccessFailedCount >= 5)
            {
                user.LockoutEnd = DateTime.UtcNow.AddMinutes(15);
                ErrorMessage = "Account locked due to multiple failed MFA attempts.";
            }
            else
            {
                ErrorMessage = "Security answers are incorrect.";
            }

            await _context.SaveChangesAsync();
            RequireMfa = true; // Keep showing security questions
            return Page();
        }

        // Success! Reset failed count
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        await _context.SaveChangesAsync();

        // Ensure user is in AllUsers role (for legacy users or if not already assigned)
        var allUsersRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.AllUsers);
        if (allUsersRole != null && !user.UserRoles.Any(ur => ur.Role.RoleName == SystemRoles.AllUsers))
        {
            var userRole = new UserRole
            {
                UserId = user.Id,
                RoleId = allUsersRole.Id,
                AssignedAt = DateTime.UtcNow
            };
            _context.UserRoles.Add(userRole);
            await _context.SaveChangesAsync();
            _logger.LogInformation("User {UserId} auto-assigned to AllUsers role during login", user.Id);
            
            // Reload user roles from database
            _context.Entry(user).Collection(u => u.UserRoles).Load();
        }

        // Create authentication cookie
        var roles = user.UserRoles.Select(ur => ur.Role.RoleName).ToList();
        await SignInUserAsync(user.Id.ToString(), user.Email, user.FullName, roles);

        _logger.LogInformation("User {Email} logged in successfully", user.Email);
        _logger.LogInformation("ReturnUrl: {ReturnUrl}, State: {State}", ReturnUrl ?? "null", State ?? "null");

        // Use common redirect logic with JWT token for cross-service authentication
        var token = _jwtService.GenerateAccessToken(user, roles);
        return this.ExecuteAuthRedirect(ReturnUrl, State, token);
    }

    public async Task<IActionResult> OnPostBreakGlassAsync()
    {
        try
        {
            _logger.LogWarning("🚨 BREAK GLASS ACCESS USED 🚨 - IP: {IP}, Time: {Time}",
                HttpContext.Connection.RemoteIpAddress,
                DateTime.UtcNow);

            // Get break glass admin user ID from configuration
            var breakGlassUserIdStr = _configuration["BreakGlassAdmin:UserId"];
            _logger.LogInformation("Break glass config value: {Value}", breakGlassUserIdStr ?? "NULL");
            
            if (string.IsNullOrEmpty(breakGlassUserIdStr) || !int.TryParse(breakGlassUserIdStr, out var breakGlassUserId))
            {
                _logger.LogError("Break glass admin user ID not configured properly. Value: '{Value}'", breakGlassUserIdStr);
                ErrorMessage = "Break glass access is not properly configured. Please contact system administrator.";
                return Page();
            }

            _logger.LogInformation("Looking for break glass admin with ID: {UserId}", breakGlassUserId);

            // Load the break glass admin user
            var adminUser = await _context.Users
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == breakGlassUserId);

            if (adminUser == null)
            {
                _logger.LogError("Break glass admin user (ID: {UserId}) not found in database", breakGlassUserId);
                ErrorMessage = "Break glass admin user not found. Please contact system administrator.";
                return Page();
            }

            _logger.LogInformation("Found admin user: {Email}, has {RoleCount} roles", adminUser.Email, adminUser.UserRoles.Count);

            // Verify user has Administrators role
            var hasAdminRole = adminUser.UserRoles.Any(ur => ur.Role.RoleName == SystemRoles.Administrators);
            if (!hasAdminRole)
            {
                _logger.LogWarning("Break glass admin user (ID: {UserId}) does not have Administrators role. Roles: {Roles}", 
                    breakGlassUserId, 
                    string.Join(", ", adminUser.UserRoles.Select(r => r.Role.RoleName)));
                ErrorMessage = "Break glass admin user does not have required Administrators role.";
                return Page();
            }

            _logger.LogInformation("Admin user has Administrators role, proceeding with sign-in");

            // Ensure break glass admin is also in AllUsers role
            var allUsersRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.AllUsers);
            if (allUsersRole != null && !adminUser.UserRoles.Any(ur => ur.Role.RoleName == SystemRoles.AllUsers))
            {
                _logger.LogInformation("Adding admin user to AllUsers role");
                var userRole = new UserRole
                {
                    UserId = adminUser.Id,
                    RoleId = allUsersRole.Id,
                    AssignedAt = DateTime.UtcNow
                };
                _context.UserRoles.Add(userRole);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Break glass admin user (ID: {UserId}) auto-assigned to AllUsers role", breakGlassUserId);
                
                // Reload user with roles from database since we just added one
                adminUser = await _context.Users
                    .Include(u => u.UserRoles)
                        .ThenInclude(ur => ur.Role)
                    .FirstOrDefaultAsync(u => u.Id == breakGlassUserId);
                
                if (adminUser == null)
                {
                    _logger.LogError("Failed to reload admin user after adding to AllUsers role");
                    ErrorMessage = "Error setting up break glass access. Please contact system administrator.";
                    return Page();
                }
            }

            // Sign in as break glass admin
            var roles = adminUser.UserRoles.Select(ur => ur.Role.RoleName).ToList();
            _logger.LogInformation("Roles for sign-in: {Roles}", string.Join(", ", roles));
            
            if (!roles.Contains(SystemRoles.Administrators))
            {
                roles.Add(SystemRoles.Administrators); // Ensure admin role
                _logger.LogInformation("Added Administrators role to list");
            }

            _logger.LogInformation("Calling SignInUserAsync with email: {Email}, roles: {Roles}", adminUser.Email, string.Join(",", roles));
            await SignInUserAsync(adminUser.Id.ToString(), adminUser.Email, adminUser.FullName, roles);

            _logger.LogWarning("User signed in via BREAK GLASS as System Administrator - Email: {Email}, UserId: {UserId}", 
                adminUser.Email, adminUser.Id);

            TempData["SuccessMessage"] = "🚨 Authenticated as System Administrator via Break Glass";

            // Handle cross-service authentication callback
            if (!string.IsNullOrEmpty(ReturnUrl) && Uri.IsWellFormedUriString(ReturnUrl, UriKind.Absolute))
            {
                // Generate JWT token for cross-service authentication
                var token = _jwtService.GenerateAccessToken(adminUser, roles);

                // Redirect to callback URL with token and state
                var separator = ReturnUrl.Contains('?') ? "&" : "?";
                var callbackUrl = $"{ReturnUrl}{separator}token={Uri.EscapeDataString(token)}";

                if (!string.IsNullOrEmpty(State))
                {
                    callbackUrl += $"&state={Uri.EscapeDataString(State)}";
                }

                _logger.LogInformation("Redirecting to callback URL");
                return Redirect(callbackUrl);
            }

            _logger.LogInformation("Redirecting to Dashboard");
            return Redirect("/Dashboard");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception in OnPostBreakGlassAsync");
            ErrorMessage = $"An error occurred during break glass access: {ex.Message}";
            return Page();
        }
    }

    private async Task SignInUserAsync(string userId, string email, string fullName, List<string> roles)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Name, fullName)
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
            });
    }
}
