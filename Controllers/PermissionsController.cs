using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/permissions")]
[Authorize] // Accept both Cookie and JWT authentication
public class PermissionsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<PermissionsController> _logger;

    public PermissionsController(
        ApplicationDbContext context,
        ILogger<PermissionsController> logger)
    {
        _context = context;
        _logger = logger;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetPermissions()
    {
        try
        {
            var permissions = await _context.Permissions
                .Where(p => p.IsActive)
                .OrderBy(p => p.Category)
                .ThenBy(p => p.PermissionName)
                .Select(p => new
                {
                    p.Id,
                    p.PermissionName,
                    p.Description,
                    p.Category,
                    p.CreatedAt
                })
                .ToListAsync();

            return Ok(permissions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching permissions");
            return StatusCode(500, new { error = "An error occurred while fetching permissions" });
        }
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetPermission(int id)
    {
        try
        {
            var permission = await _context.Permissions
                .Where(p => p.Id == id && p.IsActive)
                .Select(p => new
                {
                    p.Id,
                    p.PermissionName,
                    p.Description,
                    p.Category,
                    p.IsActive,
                    p.CreatedAt
                })
                .FirstOrDefaultAsync();

            if (permission == null)
            {
                return NotFound(new { error = "Permission not found" });
            }

            return Ok(permission);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching permission {PermissionId}", id);
            return StatusCode(500, new { error = "An error occurred while fetching permission" });
        }
    }

    [HttpPost]
    public async Task<IActionResult> CreatePermission([FromBody] CreatePermissionRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            // Check if permission name already exists
            if (await _context.Permissions.AnyAsync(p => p.PermissionName == request.PermissionName))
            {
                return BadRequest(new { error = "Permission name already exists" });
            }

            var permission = new Permission
            {
                PermissionName = request.PermissionName,
                Description = request.Description,
                Category = request.Category,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            _context.Permissions.Add(permission);
            await _context.SaveChangesAsync();

            // Automatically add new permission to Administrators role
            var adminRole = await _context.Roles
                .FirstOrDefaultAsync(r => r.RoleName == "Administrators" || r.RoleName == "Admin" || r.RoleName == "Administrator");
            
            if (adminRole != null)
            {
                var rolePermission = new RolePermission
                {
                    RoleId = adminRole.Id,
                    PermissionId = permission.Id
                };
                _context.RolePermissions.Add(rolePermission);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Permission {PermissionName} automatically added to Administrators role", permission.PermissionName);
            }

            _logger.LogInformation("Permission {PermissionName} created", permission.PermissionName);

            return CreatedAtAction(nameof(GetPermission), new { id = permission.Id }, new
            {
                permission.Id,
                permission.PermissionName,
                permission.Description,
                permission.Category
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating permission");
            return StatusCode(500, new { error = "An error occurred while creating permission" });
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdatePermission(int id, [FromBody] UpdatePermissionRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            var permission = await _context.Permissions.FindAsync(id);

            if (permission == null)
            {
                return NotFound(new { error = "Permission not found" });
            }

            permission.Description = request.Description;
            permission.Category = request.Category;

            await _context.SaveChangesAsync();

            _logger.LogInformation("Permission {PermissionName} updated", permission.PermissionName);

            return Ok(new
            {
                permission.Id,
                permission.PermissionName,
                permission.Description,
                permission.Category
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating permission {PermissionId}", id);
            return StatusCode(500, new { error = "An error occurred while updating permission" });
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeletePermission(int id)
    {
        try
        {
            var permission = await _context.Permissions
                .Include(p => p.RolePermissions)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (permission == null)
            {
                return NotFound(new { error = "Permission not found" });
            }

            if (permission.RolePermissions.Any())
            {
                return BadRequest(new { error = $"Cannot delete permission assigned to {permission.RolePermissions.Count} roles" });
            }

            permission.IsActive = false;
            await _context.SaveChangesAsync();

            _logger.LogInformation("Permission {PermissionName} deleted", permission.PermissionName);

            return Ok(new { message = $"Permission '{permission.PermissionName}' deleted successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting permission {PermissionId}", id);
            return StatusCode(500, new { error = "An error occurred while deleting permission" });
        }
    }

    [HttpGet("category/{category}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPermissionsByCategory(string category)
    {
        try
        {
            var permissions = await _context.Permissions
                .Where(p => p.Category == category && p.IsActive)
                .OrderBy(p => p.PermissionName)
                .Select(p => new
                {
                    p.Id,
                    p.PermissionName,
                    p.Description
                })
                .ToListAsync();

            return Ok(permissions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching permissions for category {Category}", category);
            return StatusCode(500, new { error = "An error occurred while fetching permissions" });
        }
    }

    [HttpGet("categories")]
    [AllowAnonymous]
    public async Task<IActionResult> GetCategories()
    {
        try
        {
            var categories = await _context.Permissions
                .Where(p => p.IsActive)
                .Select(p => p.Category)
                .Distinct()
                .OrderBy(c => c)
                .ToListAsync();

            return Ok(categories);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching permission categories");
            return StatusCode(500, new { error = "An error occurred while fetching categories" });
        }
    }
}

public class CreatePermissionRequest
{
    public string PermissionName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Category { get; set; } = string.Empty;
}

public class UpdatePermissionRequest
{
    public string? Description { get; set; }
    public string Category { get; set; } = string.Empty;
}
