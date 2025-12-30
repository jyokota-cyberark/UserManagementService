using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services;
using UserManagementService.Models;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/sync-test")]
public class SyncTestController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IUserSyncService _userSyncService;
    private readonly ILogger<SyncTestController> _logger;

    public SyncTestController(
        ApplicationDbContext context,
        IUserSyncService userSyncService,
        ILogger<SyncTestController> logger)
    {
        _context = context;
        _userSyncService = userSyncService;
        _logger = logger;
    }

    /// <summary>
    /// Test sync endpoint - triggers a no-op sync for the first user
    /// This is called by UserInventoryService to test the full round-trip sync
    /// </summary>
    [HttpPost("trigger-user-sync")]
    public async Task<IActionResult> TriggerUserSync([FromBody] TriggerSyncRequest? request)
    {
        try
        {
            // If no user ID provided, use the first user
            int? userId = request?.UserId;
            User? user;

            if (userId.HasValue)
            {
                user = await _context.Users.FindAsync(userId.Value);
                if (user == null)
                {
                    return NotFound(new { error = $"User with ID {userId} not found" });
                }
            }
            else
            {
                user = await _context.Users.FirstOrDefaultAsync();
                if (user == null)
                {
                    return NotFound(new { error = "No users found in database" });
                }
            }

            _logger.LogInformation(
                "🔄 Test Sync Triggered: User {UserId} - {UserName} (requested by UserInventoryService)",
                user.Id,
                $"{user.FirstName} {user.LastName}");

            // Create a UserChangeEvent for no-op sync test
            var userEvent = new UserChangeEvent
            {
                UserId = user.Id,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email,
                Department = user.Department,
                JobTitle = user.JobTitle,
                IsActive = user.IsActive,
                EventType = "Updated",
                EventTimestamp = DateTime.UtcNow
            };

            // Trigger sync through UserSyncService (will log and send to configured endpoints)
            await _userSyncService.SyncUserChangeAsync(userEvent);

            _logger.LogInformation(
                "✅ Test Sync Completed: User {UserId} sync event pushed to downstream systems",
                user.Id);

            return Ok(new
            {
                success = true,
                message = $"Test sync triggered for user {user.FirstName} {user.LastName}",
                userId = user.Id,
                userName = $"{user.FirstName} {user.LastName}",
                syncedAt = DateTime.UtcNow,
                note = "Check sync history and event console for details"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering test sync");
            return StatusCode(500, new { error = ex.Message });
        }
    }
}

public class TriggerSyncRequest
{
    public int? UserId { get; set; }
}
