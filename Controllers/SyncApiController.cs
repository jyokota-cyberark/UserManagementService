using Microsoft.AspNetCore.Mvc;
using UserManagementService.Data;
using UserManagementService.Services;
using UserManagementService.Models;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/sync")]
public class SyncApiController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IUserSyncService _userSyncService;
    private readonly ISyncHistoryService _syncHistoryService;
    private readonly ILogger<SyncApiController> _logger;

    public SyncApiController(
        ApplicationDbContext context,
        IUserSyncService userSyncService,
        ISyncHistoryService syncHistoryService,
        ILogger<SyncApiController> logger)
    {
        _context = context;
        _userSyncService = userSyncService;
        _syncHistoryService = syncHistoryService;
        _logger = logger;
    }

    [HttpPost("publish-test")]
    public async Task<IActionResult> PublishTestEvent()
    {
        try
        {
            var user = _context.Users.FirstOrDefault();
            if (user == null)
            {
                return BadRequest(new { error = "No users found in database" });
            }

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

            var success = await _userSyncService.SyncUserChangeAsync(userEvent);

            if (success)
            {
                _logger.LogInformation("Successfully published test event for user {UserId} via API", user.Id);

                return Ok(new
                {
                    success = true,
                    message = $"Published test event for user: {user.FirstName} {user.LastName}",
                    userId = user.Id,
                    fullName = $"{user.FirstName} {user.LastName}",
                    email = user.Email,
                    eventType = "Updated",
                    timestamp = DateTime.UtcNow
                });
            }
            else
            {
                _logger.LogWarning("Failed to publish test event for user {UserId} via API", user.Id);

                return StatusCode(500, new
                {
                    success = false,
                    error = "Failed to publish event - check sync strategy configuration and endpoint availability"
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error publishing test event via API");
            return StatusCode(500, new { success = false, error = ex.Message });
        }
    }

    [HttpPost("publish-all")]
    public async Task<IActionResult> PublishAllUsers()
    {
        try
        {
            var users = _context.Users.ToList();
            if (!users.Any())
            {
                return BadRequest(new { error = "No users found in database" });
            }

            var publishedCount = 0;
            var failedCount = 0;

            foreach (var user in users)
            {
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

                var success = await _userSyncService.SyncUserChangeAsync(userEvent);
                if (success)
                {
                    publishedCount++;
                }
                else
                {
                    failedCount++;
                }
            }

            if (failedCount == 0)
            {
                _logger.LogInformation("Successfully published {Count} user events via API", publishedCount);

                // Log sync event to sync history
                await _syncHistoryService.LogSyncAsync(
                    syncType: "BulkPublish",
                    description: $"Bulk publish operation - {publishedCount} user events published via configured sync strategy",
                    userId: null,
                    userName: null,
                    status: "Success",
                    errorMessage: null
                );

                return Ok(new
                {
                    success = true,
                    message = $"Successfully published events for all {publishedCount} users",
                    totalUsers = publishedCount,
                    publishedCount = publishedCount,
                    failedCount = 0,
                    timestamp = DateTime.UtcNow,
                    strategy = "Configured Sync Strategy"
                });
            }
            else if (publishedCount > 0)
            {
                _logger.LogWarning("Partially published user events via API: {Published} succeeded, {Failed} failed", publishedCount, failedCount);

                // Log sync event to sync history
                await _syncHistoryService.LogSyncAsync(
                    syncType: "BulkPublish",
                    description: $"Bulk publish operation - {publishedCount} user events published, {failedCount} failed",
                    userId: null,
                    userName: null,
                    status: "PartialSuccess",
                    errorMessage: $"{failedCount} events failed to publish"
                );

                return StatusCode(500, new
                {
                    success = false,
                    error = $"Partial failure: {publishedCount} succeeded, {failedCount} failed",
                    totalUsers = users.Count,
                    publishedCount = publishedCount,
                    failedCount = failedCount
                });
            }
            else
            {
                _logger.LogError("Failed to publish any user events via API");

                // Log sync event to sync history
                await _syncHistoryService.LogSyncAsync(
                    syncType: "BulkPublish",
                    description: $"Bulk publish operation failed - 0 of {failedCount} user events published",
                    userId: null,
                    userName: null,
                    status: "Failed",
                    errorMessage: "Failed to publish any events - check sync strategy configuration and endpoint availability"
                );

                return StatusCode(500, new
                {
                    success = false,
                    error = "Failed to publish any events - check sync strategy configuration and endpoint availability",
                    totalUsers = users.Count,
                    publishedCount = 0,
                    failedCount = failedCount
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error publishing all users via API");
            return StatusCode(500, new { success = false, error = ex.Message });
        }
    }

    /// <summary>
    /// Clear all sync history entries
    /// </summary>
    [HttpDelete("history/clear")]
    public async Task<IActionResult> ClearSyncHistory()
    {
        try
        {
            var deletedCount = await _syncHistoryService.ClearAllAsync();
            
            _logger.LogInformation("Cleared {Count} sync history entries via API", deletedCount);
            
            return Ok(new
            {
                success = true,
                message = $"Successfully cleared {deletedCount} sync history entries",
                deletedCount = deletedCount
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error clearing sync history via API");
            return StatusCode(500, new
            {
                success = false,
                error = "Failed to clear sync history",
                message = ex.Message
            });
        }
    }

    /// <summary>
    /// Get recent sync history
    /// </summary>
    [HttpGet("history")]
    public async Task<IActionResult> GetSyncHistory([FromQuery] int count = 50)
    {
        try
        {
            var history = await _syncHistoryService.GetRecentHistoryAsync(count);
            
            return Ok(new
            {
                success = true,
                count = history.Count,
                history = history
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving sync history via API");
            return StatusCode(500, new
            {
                success = false,
                error = "Failed to retrieve sync history",
                message = ex.Message
            });
        }
    }
}
