using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;
using UserManagementService.ViewModels;

namespace UserManagementService.Controllers;

public class UsersController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IUserSyncService _userSyncService;
    private readonly IConfigService _configService;

    public UsersController(ApplicationDbContext context, IUserSyncService userSyncService, IConfigService configService)
    {
        _context = context;
        _userSyncService = userSyncService;
        _configService = configService;
    }

    // GET: Users
    public async Task<IActionResult> Index(string? searchTerm, string? departmentFilter, bool? isActiveFilter, string? sortBy, int page = 1)
    {
        int pageSize = 10;
        
        var query = _context.Users.AsQueryable();

        // Apply search filter
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query = query.Where(u => 
                u.FirstName.Contains(searchTerm) || 
                u.LastName.Contains(searchTerm) || 
                u.Email.Contains(searchTerm));
        }

        // Apply department filter
        if (!string.IsNullOrWhiteSpace(departmentFilter))
        {
            query = query.Where(u => u.Department == departmentFilter);
        }

        // Apply active status filter
        if (isActiveFilter.HasValue)
        {
            query = query.Where(u => u.IsActive == isActiveFilter.Value);
        }

        // Apply sorting
        query = sortBy switch
        {
            "email" => query.OrderBy(u => u.Email),
            "department" => query.OrderBy(u => u.Department).ThenBy(u => u.LastName),
            "date" => query.OrderByDescending(u => u.CreatedDate),
            _ => query.OrderBy(u => u.LastName).ThenBy(u => u.FirstName)
        };

        var totalCount = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        
        var users = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var departments = await _context.Users
            .Where(u => !string.IsNullOrEmpty(u.Department))
            .Select(u => u.Department!)
            .Distinct()
            .OrderBy(d => d)
            .ToListAsync();

        var viewModel = new UserListViewModel
        {
            Users = users,
            CurrentPage = page,
            TotalPages = totalPages,
            PageSize = pageSize,
            TotalCount = totalCount,
            SearchTerm = searchTerm,
            DepartmentFilter = departmentFilter,
            IsActiveFilter = isActiveFilter,
            SortBy = sortBy,
            Departments = departments
        };

        return View(viewModel);
    }

    // GET: Users/Details/5
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var user = await _context.Users.FirstOrDefaultAsync(m => m.Id == id);
        if (user == null)
        {
            return NotFound();
        }

        return View(user);
    }

    // GET: Users/Create
    public IActionResult Create()
    {
        return View();
    }

    // POST: Users/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("FirstName,LastName,Email,PhoneNumber,Department,JobTitle,Address,City,Country,DateOfBirth,Bio,IsActive")] User user)
    {
        if (ModelState.IsValid)
        {
            user.CreatedDate = DateTime.Now;
            user.UpdatedDate = DateTime.Now;
            _context.Add(user);
            await _context.SaveChangesAsync();
            
            // Auto-assign to AllUsers role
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
            
            // Sync user change using configured strategy with full entity data
            await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Created"));
            
            TempData["SuccessMessage"] = "User created successfully.";
            return RedirectToAction(nameof(Index));
        }
        return View(user);
    }

    // GET: Users/Edit/5
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var user = await _context.Users.FindAsync(id);
        if (user == null)
        {
            return NotFound();
        }
        return View(user);
    }

    // POST: Users/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,FirstName,LastName,Email,PhoneNumber,Department,JobTitle,Address,City,Country,DateOfBirth,CreatedDate,Bio,IsActive")] User user)
    {
        if (id != user.Id)
        {
            return NotFound();
        }

        if (ModelState.IsValid)
        {
            try
            {
                user.UpdatedDate = DateTime.Now;
                _context.Update(user);
                await _context.SaveChangesAsync();
                
                // Sync user change using configured strategy with full entity data
                await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Updated"));
                
                TempData["SuccessMessage"] = "User updated successfully.";
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!UserExists(user.Id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }
            return RedirectToAction(nameof(Details), new { id = user.Id });
        }
        return View(user);
    }

    // POST: Users/Delete/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await _context.Users.FindAsync(id);
        if (user != null)
        {
            // Prevent deleting the System Administrator
            var breakGlassConfig = await _configService.GetBreakGlassAdminConfigAsync();
            if (breakGlassConfig.UserId == id)
            {
                TempData["ErrorMessage"] = "Cannot delete the System Administrator user.";
                return RedirectToAction(nameof(Index));
            }

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();
            
            // Sync user change using configured strategy with full entity data
            await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Deleted"));
            
            TempData["SuccessMessage"] = "User deleted successfully.";
        }

        return RedirectToAction(nameof(Index));
    }

    private bool UserExists(int id)
    {
        return _context.Users.Any(e => e.Id == id);
    }
}
