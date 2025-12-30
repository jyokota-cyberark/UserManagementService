using Microsoft.AspNetCore.SignalR;
using UserManagementService.Hubs;
using UserManagementService.Models;

namespace UserManagementService.Services;

public interface ISyncNotificationService
{
    Task NotifySyncEvent(string eventType, UserChangeEvent userEvent, string? strategy = null);
}

public class SyncNotificationService : ISyncNotificationService
{
    private readonly IHubContext<SyncHub> _hubContext;
    private readonly ILogger<SyncNotificationService> _logger;

    public SyncNotificationService(
        IHubContext<SyncHub> hubContext,
        ILogger<SyncNotificationService> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task NotifySyncEvent(string eventType, UserChangeEvent userEvent, string? strategy = null)
    {
        try
        {
            var notificationData = new
            {
                EventType = eventType,
                UserId = userEvent.UserId,
                FirstName = userEvent.FirstName ?? string.Empty,
                LastName = userEvent.LastName ?? string.Empty,
                FullName = $"{userEvent.FirstName} {userEvent.LastName}".Trim(),
                Email = userEvent.Email ?? string.Empty,
                Department = userEvent.Department ?? string.Empty,
                JobTitle = userEvent.JobTitle ?? string.Empty,
                IsActive = userEvent.IsActive,
                Timestamp = userEvent.EventTimestamp,
                Strategy = strategy ?? "Unknown",
                Topic = "user-changes"
            };

            await _hubContext.Clients.Group("SyncEvents")
                .SendAsync("SyncEventPublished", notificationData);

            _logger.LogInformation("SignalR: SyncEventPublished notification sent for user {UserId} - {EventType}",
                userEvent.UserId, eventType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send SignalR sync notification for user {UserId}", userEvent.UserId);
        }
    }
}
