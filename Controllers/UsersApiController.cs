using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/users")]
public class UsersApiController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<UsersApiController> _logger;
    private readonly IUserSyncService _userSyncService;
    private readonly IUserService _userService;

    public UsersApiController(
        ApplicationDbContext context, 
        ILogger<UsersApiController> logger,
        IUserSyncService userSyncService,
        IUserService userService)
    {
        _context = context;
        _logger = logger;
        _userSyncService = userSyncService;
        _userService = userService;
    }

    // GET: api/users
    [HttpGet]
    public async Task<IActionResult> GetAllUsers()
    {
        try
        {
            var users = await _context.Users.ToListAsync();
            _logger.LogInformation("Retrieved {Count} users via API", users.Count);
            return Ok(users);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving users via API");
            return StatusCode(500, new { error = "An error occurred while retrieving users" });
        }
    }

    // GET: api/users/{id}
    [HttpGet("{id}")]
    public async Task<IActionResult> GetUser(int id)
    {
        try
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound(new { error = $"User with ID {id} not found" });
            }

            _logger.LogInformation("Retrieved user {UserId} via API", id);
            return Ok(user);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving user {UserId} via API", id);
            return StatusCode(500, new { error = "An error occurred while retrieving the user" });
        }
    }

    // GET: api/users/count
    [HttpGet("count")]
    public async Task<IActionResult> GetUserCount()
    {
        try
        {
            var count = await _context.Users.CountAsync();
            return Ok(new { count });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting user count via API");
            return StatusCode(500, new { error = "An error occurred while getting user count" });
        }
    }

    // GET: api/users/me/permissions
    [HttpGet("me/permissions")]
    public async Task<IActionResult> GetCurrentUserPermissions()
    {
        try
        {
            var userClaim = User.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier");
            if (userClaim == null || !int.TryParse(userClaim.Value, out int userId))
            {
                return Unauthorized(new { error = "User not authenticated" });
            }

            var user = await _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .ThenInclude(r => r.RolePermissions)
                .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
            {
                return NotFound(new { error = "User not found" });
            }

            // Check if user is in Administrators role
            // System Administrators implicitly have all permissions
            var isAdministrator = user.UserRoles.Any(ur => 
                ur.Role.RoleName == "Admin" || 
                ur.Role.RoleName == "Administrator" || 
                ur.Role.RoleName == "Administrators" ||
                ur.Role.RoleName == "SystemAdministrator");

            // Collect all permissions
            var permissions = new List<object>();
            var processedPermissionIds = new HashSet<int>();

            foreach (var userRole in user.UserRoles)
            {
                foreach (var rolePermission in userRole.Role.RolePermissions)
                {
                    if (processedPermissionIds.Add(rolePermission.Permission.Id))
                    {
                        permissions.Add(new
                        {
                            rolePermission.Permission.Id,
                            rolePermission.Permission.PermissionName,
                            rolePermission.Permission.Category,
                            rolePermission.Permission.Description
                        });
                    }
                }
            }

            _logger.LogInformation("Retrieved permissions for user {UserId}. IsAdministrator: {IsAdmin}, PermissionCount: {PermissionCount}", 
                userId, isAdministrator, permissions.Count);

            return Ok(new
            {
                userId,
                isAdministrator,
                permissions
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving current user permissions via API");
            return StatusCode(500, new { error = "An error occurred while retrieving permissions" });
        }
    }

    // GET: api/users/search?search=term&limit=10
    [HttpGet("search")]
    [AllowAnonymous]
    public async Task<IActionResult> SearchUsers([FromQuery] string? search = "", [FromQuery] int limit = 10)
    {
        try
        {
            if (limit > 50) limit = 50; // Cap at 50 to prevent abuse
            
            var query = _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var searchLower = search.ToLower();
                query = query.Where(u =>
                    u.FirstName.ToLower().Contains(searchLower) ||
                    u.LastName.ToLower().Contains(searchLower) ||
                    u.Email.ToLower().Contains(searchLower) ||
                    (u.Department != null && u.Department.ToLower().Contains(searchLower)) ||
                    (u.JobTitle != null && u.JobTitle.ToLower().Contains(searchLower)));
            }

            var users = await query
                .OrderBy(u => u.FirstName)
                .ThenBy(u => u.LastName)
                .Take(limit)
                .Select(u => new
                {
                    u.Id,
                    u.FirstName,
                    u.LastName,
                    name = $"{u.FirstName} {u.LastName}",
                    u.Email,
                    u.Department,
                    u.JobTitle,
                    u.IsActive,
                    roleCount = u.UserRoles.Count,
                    roles = u.UserRoles.Select(ur => ur.Role.RoleName).ToList()
                })
                .ToListAsync();

            _logger.LogInformation("Searched users with term '{Search}' and got {Count} results", search, users.Count);
            return Ok(users);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching users");
            return StatusCode(500, new { error = "An error occurred while searching users" });
        }
    }

    // GET: api/users/by-username/{username}
    [HttpGet("by-username/{username}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetUserByUsername(string username)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Username == username.ToLower());
        if (user == null) return NotFound(new { error = "User not found" });
        return Ok(new { user.Id, user.Username, user.FirstName, user.LastName, user.Email, user.IsActive });
    }

    // POST: api/users
    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = new User
            {
                FirstName = request.FirstName,
                LastName = request.LastName,
                Email = request.Email,
                PhoneNumber = request.PhoneNumber,
                Department = request.Department,
                JobTitle = request.JobTitle,
                Address = request.Address,
                City = request.City,
                Country = request.Country,
                DateOfBirth = request.DateOfBirth,
                Bio = request.Bio,
                IsActive = request.IsActive
            };

            // Use UserService to create user with transformations
            var createdUser = await _userService.CreateUserAsync(user);

            // Auto-assign to AllUsers role
            var allUsersRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.AllUsers);
            if (allUsersRole != null)
            {
                var userRole = new UserRole
                {
                    UserId = createdUser.Id,
                    RoleId = allUsersRole.Id,
                    AssignedAt = DateTime.UtcNow
                };
                _context.UserRoles.Add(userRole);
                await _context.SaveChangesAsync();
                _logger.LogInformation("User {UserId} auto-assigned to AllUsers role", createdUser.Id);
            }

            // Sync user change using configured strategy
            await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(createdUser, "Created"));

            _logger.LogInformation("Created user {UserId} via API with transformations applied", createdUser.Id);
            return CreatedAtAction(nameof(GetUser), new { id = createdUser.Id }, createdUser);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating user via API");
            return StatusCode(500, new { error = "An error occurred while creating the user", details = ex.Message });
        }
    }

    // PUT: api/users/{id}
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUser(int id, [FromBody] UpdateUserRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound(new { error = $"User with ID {id} not found" });
            }

            // Update fields
            user.FirstName = request.FirstName ?? user.FirstName;
            user.LastName = request.LastName ?? user.LastName;
            user.Email = request.Email ?? user.Email;
            user.PhoneNumber = request.PhoneNumber ?? user.PhoneNumber;
            user.Department = request.Department ?? user.Department;
            user.JobTitle = request.JobTitle ?? user.JobTitle;
            user.Address = request.Address ?? user.Address;
            user.City = request.City ?? user.City;
            user.Country = request.Country ?? user.Country;
            if (request.DateOfBirth.HasValue)
                user.DateOfBirth = request.DateOfBirth.Value;
            user.Bio = request.Bio ?? user.Bio;
            if (request.IsActive.HasValue)
                user.IsActive = request.IsActive.Value;

            // Use UserService to update user with transformations
            var updatedUser = await _userService.UpdateUserAsync(user);

            // Sync user change using configured strategy
            await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(updatedUser, "Updated"));

            _logger.LogInformation("Updated user {UserId} via API with transformations applied", updatedUser.Id);
            return Ok(updatedUser);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating user {UserId} via API", id);
            return StatusCode(500, new { error = "An error occurred while updating the user", details = ex.Message });
        }
    }

    // DELETE: api/users/{id}
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        try
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound(new { error = $"User with ID {id} not found" });
            }

            // Sync deletion event before removing from database
            await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Deleted"));

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Deleted user {UserId} via API and published to Kafka", id);
            return Ok(new { message = $"User {id} deleted successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting user {UserId} via API", id);
            return StatusCode(500, new { error = "An error occurred while deleting the user", details = ex.Message });
        }
    }

    // GET: api/users/display-info
    [HttpGet("display-info")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAllUserDisplayInfo()
    {
        try
        {
            var users = await _context.Users
                .Where(u => u.IsActive)
                .Select(u => new UserDisplayInfoDto
                {
                    UserId = u.Id,
                    FirstName = u.FirstName,
                    LastName = u.LastName,
                    Email = u.Email,
                    IsActive = u.IsActive,
                    UpdatedAt = u.UpdatedDate
                })
                .ToListAsync();

            _logger.LogInformation("Retrieved display info for {Count} active users", users.Count);
            return Ok(users);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving user display info");
            return StatusCode(500, new { error = "An error occurred while retrieving user display info" });
        }
    }
}

// DTOs
public class CreateUserRequest
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Department { get; set; }
    public string? JobTitle { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public DateTime DateOfBirth { get; set; } = DateTime.UtcNow.AddYears(-30); // Default age 30
    public string? Bio { get; set; }
    public bool IsActive { get; set; } = true;
}

public class UpdateUserRequest
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Department { get; set; }
    public string? JobTitle { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string? Bio { get; set; }
    public bool? IsActive { get; set; }
}

public class UserDisplayInfoDto
{
    public int UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class RoleDisplayInfoDto
{
    public int RoleId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
