using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;

namespace UserManagementService.Pages;

[Authorize]
public class DashboardModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<DashboardModel> _logger;

    public string UserName { get; set; } = string.Empty;
    public List<string> UserRoles { get; set; } = new();
    public int TotalUsers { get; set; }
    public int ActiveUsers { get; set; }
    public int TotalRoles { get; set; }

    public DashboardModel(ApplicationDbContext context, ILogger<DashboardModel> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task OnGetAsync()
    {
        // Get current user info from claims
        UserName = User.Identity?.Name ?? "Unknown User";
        UserRoles = User.Claims
            .Where(c => c.Type == System.Security.Claims.ClaimTypes.Role)
            .Select(c => c.Value)
            .ToList();

        // Get statistics
        TotalUsers = await _context.Users.CountAsync();
        ActiveUsers = await _context.Users.CountAsync(u => u.IsActive);
        TotalRoles = await _context.Roles.CountAsync();

        _logger.LogInformation("User {UserName} accessed dashboard", UserName);
    }
}
