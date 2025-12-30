using Microsoft.AspNetCore.SignalR;

namespace UserManagementService.Hubs;

/// <summary>
/// SignalR Hub for broadcasting sync events in real-time
/// </summary>
public class SyncHub : Hub
{
    // Generic method for joining any group
    public async Task JoinGroup(string groupName)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
    }

    // Generic method for leaving any group
    public async Task LeaveGroup(string groupName)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
    }

    public override async Task OnConnectedAsync()
    {
        // Automatically add users to the SyncEvents group when they connect
        await Groups.AddToGroupAsync(Context.ConnectionId, "SyncEvents");
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, "SyncEvents");
        await base.OnDisconnectedAsync(exception);
    }
}
