using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class SyncConsoleModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IUserSyncService _userSyncService;
    private readonly ISyncHistoryService _syncHistoryService;
    private readonly ILogger<SyncConsoleModel> _logger;

    public SyncConsoleModel(
        ApplicationDbContext context,
        IUserSyncService userSyncService,
        ISyncHistoryService syncHistoryService,
        ILogger<SyncConsoleModel> logger)
    {
        _context = context;
        _userSyncService = userSyncService;
        _syncHistoryService = syncHistoryService;
        _logger = logger;
    }

    public string? Message { get; set; }
    public bool IsSuccess { get; set; }
    public int TotalUsers { get; set; }
    public int TotalEventsPublished { get; set; }
    public List<SyncHistory> RecentSyncHistory { get; set; } = new();

    public async Task OnGetAsync()
    {
        TotalUsers = await _context.Users.CountAsync();
        RecentSyncHistory = await _syncHistoryService.GetRecentHistoryAsync(30);
    }

    public async Task<IActionResult> OnPostPublishAllUsersAsync()
    {
        try
        {
            _logger.LogInformation("Publishing all users as 'Updated' events from Sync Console");
            
            var users = await _context.Users.ToListAsync();
            TotalEventsPublished = 0;

            foreach (var user in users)
            {
                await _userSyncService.SyncUserChangeAsync(new UserChangeEvent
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
                });
                TotalEventsPublished++;
            }

            TotalUsers = users.Count;
            
            // Log sync event to sync history
            await _syncHistoryService.LogSyncAsync(
                syncType: "BulkPublish",
                description: $"Bulk publish operation from Sync Console - {TotalEventsPublished} user events published via configured sync strategy",
                userId: null,
                userName: null,
                status: "Success",
                errorMessage: null
            );
            
            RecentSyncHistory = await _syncHistoryService.GetRecentHistoryAsync(30);
            Message = $"Successfully synced {TotalEventsPublished} user events!";
            IsSuccess = true;
            _logger.LogInformation("Manual push completed successfully from Sync Console - {Count} events published", TotalEventsPublished);
        }
        catch (Exception ex)
        {
            Message = $"Error during push: {ex.Message}";
            IsSuccess = false;
            TotalUsers = await _context.Users.CountAsync();
            RecentSyncHistory = await _syncHistoryService.GetRecentHistoryAsync(30);
            _logger.LogError(ex, "Error during manual push from Sync Console");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostPublishTestEventAsync()
    {
        try
        {
            var firstUser = await _context.Users.FirstOrDefaultAsync();
            if (firstUser == null)
            {
                Message = "No users found to publish test event.";
                IsSuccess = false;
                return Page();
            }

            await _userSyncService.SyncUserChangeAsync(new UserChangeEvent
            {
                UserId = firstUser.Id,
                FirstName = firstUser.FirstName,
                LastName = firstUser.LastName,
                Email = firstUser.Email,
                Department = firstUser.Department,
                JobTitle = firstUser.JobTitle,
                IsActive = firstUser.IsActive,
                EventType = "Updated",
                EventTimestamp = DateTime.UtcNow
            });

            TotalUsers = await _context.Users.CountAsync();
            TotalEventsPublished = 1;
            RecentSyncHistory = await _syncHistoryService.GetRecentHistoryAsync(30);
            Message = $"Successfully synced test event for user: {firstUser.FullName}";
            IsSuccess = true;
            _logger.LogInformation("Test event published from Sync Console for user {UserId}", firstUser.Id);
        }
        catch (Exception ex)
        {
            Message = $"Error publishing test event: {ex.Message}";
            IsSuccess = false;
            TotalUsers = await _context.Users.CountAsync();
            RecentSyncHistory = await _syncHistoryService.GetRecentHistoryAsync(30);
            _logger.LogError(ex, "Error publishing test event from Sync Console");
        }

        return Page();
    }
}
