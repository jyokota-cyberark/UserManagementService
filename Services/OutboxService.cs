using UserManagementService.Data;
using UserManagementService.Models;
using System.Text.Json;

namespace UserManagementService.Services;

public interface IOutboxService
{
    Task AddMessageAsync(string topic, string eventType, object eventData);
}

public class OutboxService : IOutboxService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<OutboxService> _logger;

    public OutboxService(ApplicationDbContext context, ILogger<OutboxService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task AddMessageAsync(string topic, string eventType, object eventData)
    {
        var message = new OutboxMessage
        {
            Topic = topic,
            EventType = eventType,
            Payload = JsonSerializer.Serialize(eventData)
        };

        _context.OutboxMessages.Add(message);
        await _context.SaveChangesAsync();
        
        _logger.LogInformation("Added outbox message {MessageId} for topic {Topic}", message.Id, topic);
    }
}
