using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;
using EntityContracts;

namespace UserManagementService.Services;

public class OutboxPublisherService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<OutboxPublisherService> _logger;
    private readonly TimeSpan _pollingInterval = TimeSpan.FromSeconds(5);

    public OutboxPublisherService(
        IServiceProvider serviceProvider,
        ILogger<OutboxPublisherService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Outbox Publisher Service started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingMessages(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing outbox messages");
            }

            await Task.Delay(_pollingInterval, stoppingToken);
        }
    }

    private async Task ProcessPendingMessages(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var kafkaProducer = scope.ServiceProvider.GetRequiredService<IConfigurableKafkaProducerService>();

        var pendingMessages = await context.OutboxMessages
            .Where(m => m.Status == "Pending" && m.RetryCount < 5)
            .OrderBy(m => m.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        foreach (var message in pendingMessages)
        {
            try
            {
                await PublishMessageAsync(kafkaProducer, message);
                
                message.Status = "Processed";
                message.ProcessedAt = DateTime.UtcNow;
                message.ErrorMessage = null;
                
                _logger.LogInformation("Published outbox message {MessageId} to topic {Topic}", 
                    message.Id, message.Topic);
            }
            catch (Exception ex)
            {
                message.RetryCount++;
                message.ErrorMessage = ex.Message.Length > 500 ? ex.Message.Substring(0, 500) : ex.Message;
                
                if (message.RetryCount >= 5)
                {
                    message.Status = "Failed";
                    _logger.LogError(ex, "Failed to publish outbox message {MessageId} after {RetryCount} retries", 
                        message.Id, message.RetryCount);
                }
                else
                {
                    _logger.LogWarning(ex, "Failed to publish outbox message {MessageId}, retry {RetryCount}/5", 
                        message.Id, message.RetryCount);
                }
            }

            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task PublishMessageAsync(IConfigurableKafkaProducerService producer, OutboxMessage message)
    {
        switch (message.EventType)
        {
            case "UserChange":
                var userEvent = System.Text.Json.JsonSerializer.Deserialize<UserChangeEvent>(message.Payload);
                await producer.PublishUserChangeEventAsync(userEvent!);
                break;
                
            case "RoleChange":
                var roleEvent = System.Text.Json.JsonSerializer.Deserialize<RoleChangeEvent>(message.Payload);
                await producer.PublishRoleChangeEventAsync(roleEvent!);
                break;
                
            case "RoleMemberChange":
                var memberEvent = System.Text.Json.JsonSerializer.Deserialize<RoleMemberChangeEvent>(message.Payload);
                await producer.PublishRoleMemberChangeEventAsync(memberEvent!);
                break;
                
            default:
                throw new InvalidOperationException($"Unknown event type: {message.EventType}");
        }
    }
}
