using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;
using UserManagementService.Services.Cache;

namespace UserManagementService.Pages;

public class UsersModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IUserRoleCacheService? _cacheService;

    public UsersModel(ApplicationDbContext context, IConfiguration configuration, IServiceProvider serviceProvider)
    {
        _context = context;
        _configuration = configuration;
        // Try to resolve cache service - it may not be available if Redis is disabled
        _cacheService = serviceProvider.GetService(typeof(IUserRoleCacheService)) as IUserRoleCacheService;
    }

    public List<User> Users { get; set; } = new();
    public int CurrentPage { get; set; } = 1;
    public int PageSize { get; set; } = 15;
    public int TotalPages { get; set; }
    public int TotalUsers { get; set; }
    public string SearchTerm { get; set; } = string.Empty;
    public string DepartmentFilter { get; set; } = string.Empty;
    public bool? ActiveFilter { get; set; }
    public int[] AllowedPageSizes { get; set; } = PaginationHelper.AllowedPageSizes;

    public async Task OnGetAsync(int pageNumber = 1, int pageSize = 0, string searchTerm = "", string department = "", bool? isActive = null)
    {
        CurrentPage = pageNumber < 1 ? 1 : pageNumber;
        SearchTerm = searchTerm;
        DepartmentFilter = department;
        
        // Validate and set page size
        try
        {
            PageSize = PaginationHelper.ValidatePageSize(pageSize);
        }
        catch (ArgumentException)
        {
            PageSize = PaginationHelper.DefaultPageSize;
        }
        
        // Set sync strategy for the view
        ViewData["SyncStrategy"] = _configuration["SyncStrategy"] ?? "Direct";
        ActiveFilter = isActive;

        var query = _context.Users.AsQueryable();

        // Apply search filter
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query = query.Where(u => 
                u.FirstName.Contains(searchTerm) || 
                u.LastName.Contains(searchTerm) || 
                u.Email.Contains(searchTerm) ||
                u.Department!.Contains(searchTerm));
        }

        // Apply department filter
        if (!string.IsNullOrWhiteSpace(department))
        {
            query = query.Where(u => u.Department == department);
        }

        // Apply active status filter
        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        TotalUsers = await query.CountAsync();
        TotalPages = PaginationHelper.CalculateTotalPages(TotalUsers, PageSize);

        // Ensure current page is within valid range
        if (CurrentPage > TotalPages && TotalPages > 0)
        {
            CurrentPage = TotalPages;
        }

        Users = await query
            .OrderBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .Skip(PaginationHelper.CalculateSkip(CurrentPage, PageSize))
            .Take(PageSize)
            .ToListAsync();
    }

    public List<string> GetDepartments()
    {
        return _context.Users
            .Where(u => !string.IsNullOrEmpty(u.Department))
            .Select(u => u.Department!)
            .Distinct()
            .OrderBy(d => d)
            .ToList();
    }
}
