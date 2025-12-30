using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using UserManagementService.Services;

namespace UserManagementService.Hubs
{
    [Authorize]
    public class PerformanceTestingHub : Hub<IPerformanceTestingHubClient>
    {
        private readonly ILogger<PerformanceTestingHub> _logger;

        public PerformanceTestingHub(ILogger<PerformanceTestingHub> logger)
        {
            _logger = logger;
        }

        public async Task SubscribeToTestRun(string testRunId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"test-run-{testRunId}");
            _logger.LogInformation("Client {connectionId} subscribed to test run {testRunId}",
                Context.ConnectionId, testRunId);
        }

        public async Task UnsubscribeFromTestRun(string testRunId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"test-run-{testRunId}");
            _logger.LogInformation("Client {connectionId} unsubscribed from test run {testRunId}",
                Context.ConnectionId, testRunId);
        }

        public override async Task OnConnectedAsync()
        {
            _logger.LogInformation("Client connected: {connectionId}", Context.ConnectionId);
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            _logger.LogInformation("Client disconnected: {connectionId}", Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }
    }

    public interface IPerformanceTestingHubClient
    {
        Task ReceiveProgressUpdate(ProgressUpdate update);
        Task ReceiveCompleted(object metrics);
        Task ReceiveError(string errorMessage);
    }

    public static class PerformanceTestingHubExtensions
    {
        public static async Task SendProgressUpdate(this IHubContext<PerformanceTestingHub, IPerformanceTestingHubClient> hubContext,
            string testRunId, ProgressUpdate update)
        {
            await hubContext.Clients.Group($"test-run-{testRunId}")
                .ReceiveProgressUpdate(update);
        }

        public static async Task SendCompleted(this IHubContext<PerformanceTestingHub, IPerformanceTestingHubClient> hubContext,
            string testRunId, object metrics)
        {
            await hubContext.Clients.Group($"test-run-{testRunId}")
                .ReceiveCompleted(metrics);
        }

        public static async Task SendError(this IHubContext<PerformanceTestingHub, IPerformanceTestingHubClient> hubContext,
            string testRunId, string errorMessage)
        {
            await hubContext.Clients.Group($"test-run-{testRunId}")
                .ReceiveError(errorMessage);
        }
    }
}
