using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services.Cache;

namespace UserManagementService.Pages;

public class RolesModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<RolesModel> _logger;
    private readonly IUserRoleCacheService? _cacheService;

    public RolesModel(ApplicationDbContext context, ILogger<RolesModel> logger, IServiceProvider serviceProvider)
    {
        _context = context;
        _logger = logger;
        // Try to resolve cache service - it may not be available if Redis is disabled
        _cacheService = serviceProvider.GetService(typeof(IUserRoleCacheService)) as IUserRoleCacheService;
    }

    public void OnGet()
    {
        // Page loads with roles fetched via JavaScript API call
        // Cache service available for API endpoints
    }
}
