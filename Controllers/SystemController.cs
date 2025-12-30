using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

/// <summary>
/// System and configuration endpoints for the User Management Service
/// </summary>
[ApiController]
[Route("api/system")]
public class SystemController : ControllerBase
{
    private readonly IConfigService _configService;
    private readonly ApplicationDbContext _context;
    private readonly ILogger<SystemController> _logger;

    public SystemController(
        IConfigService configService,
        ApplicationDbContext context,
        ILogger<SystemController> logger)
    {
        _configService = configService;
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Gets the break glass admin user ID from configuration
    /// </summary>
    /// <returns>Break glass admin user ID</returns>
    [HttpGet("break-glass-admin")]
    [AllowAnonymous]
    public async Task<IActionResult> GetBreakGlassAdminInfo()
    {
        try
        {
            var config = await _configService.GetBreakGlassAdminConfigAsync();
            
            return Ok(new
            {
                userId = config.UserId,
                description = config.Description,
                isConfigured = config.UserId.HasValue
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving break glass admin configuration");
            return StatusCode(500, new { error = "Failed to retrieve break glass admin information" });
        }
    }

    /// <summary>
    /// Sets the break glass admin user ID in configuration
    /// </summary>
    /// <param name="userId">The user ID to set as break glass admin</param>
    /// <returns>Confirmation of the update</returns>
    [HttpPost("break-glass-admin/{userId:int}")]
    [Authorize(Roles = "Administrators")]
    public async Task<IActionResult> SetBreakGlassAdminInfo(int userId)
    {
        try
        {
            await _configService.SetValueAsync("BreakGlassAdmin:UserId", userId.ToString());
            _logger.LogWarning("Break glass admin user ID updated to {UserId} by {User}", userId, User.Identity?.Name);
            
            return Ok(new
            {
                userId = userId,
                message = "Break glass admin user ID updated successfully"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting break glass admin configuration");
            return StatusCode(500, new { error = "Failed to update break glass admin configuration" });
        }
    }

    /// <summary>
    /// Health check endpoint
    /// </summary>
    /// <returns>Service health status</returns>
    [HttpGet("health")]
    [AllowAnonymous]
    public IActionResult GetHealth()
    {
        return Ok(new
        {
            status = "healthy",
            service = "User Management Service",
            timestamp = DateTime.UtcNow,
            version = "1.0"
        });
    }

    /// <summary>
    /// Diagnostic endpoint for break glass admin setup
    /// </summary>
    /// <returns>Diagnostic information</returns>
    [HttpGet("break-glass-diagnostics")]
    [AllowAnonymous]
    public async Task<IActionResult> GetBreakGlassDiagnostics()
    {
        try
        {
            var config = await _configService.GetBreakGlassAdminConfigAsync();
            var adminUser = config.UserId.HasValue 
                ? await _context.Users
                    .Include(u => u.UserRoles)
                        .ThenInclude(ur => ur.Role)
                    .FirstOrDefaultAsync(u => u.Id == config.UserId)
                : null;

            var adminRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.Administrators);
            var allUsersRole = await _context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.AllUsers);

            return Ok(new
            {
                breakGlassConfig = new
                {
                    userId = config.UserId,
                    configured = config.UserId.HasValue,
                    description = config.Description
                },
                adminUser = adminUser == null ? null : new
                {
                    id = adminUser.Id,
                    email = adminUser.Email,
                    fullName = adminUser.FullName,
                    isActive = adminUser.IsActive,
                    roles = adminUser.UserRoles.Select(ur => new { id = ur.Role.Id, name = ur.Role.RoleName })
                },
                roles = new
                {
                    administrators = adminRole == null ? null : new { id = adminRole.Id, name = adminRole.RoleName },
                    allUsers = allUsersRole == null ? null : new { id = allUsersRole.Id, name = allUsersRole.RoleName }
                },
                userCount = await _context.Users.CountAsync(),
                roleCount = await _context.Roles.CountAsync()
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in break glass diagnostics");
            return StatusCode(500, new { error = $"Diagnostic error: {ex.Message}" });
        }
    }
}
