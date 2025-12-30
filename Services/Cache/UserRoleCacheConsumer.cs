using Confluent.Kafka;
using UserManagementService.Models.Cache;
using System.Text.Json;

namespace UserManagementService.Services.Cache;

public class UserRoleCacheConsumer : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<UserRoleCacheConsumer> _logger;
    private readonly IConfiguration _configuration;
    private IConsumer<string, byte[]>? _consumer;

    public UserRoleCacheConsumer(
        IServiceProvider serviceProvider,
        ILogger<UserRoleCacheConsumer> logger,
        IConfiguration configuration)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("User/Role Cache Consumer started for UserManagementService...");

        try
        {
            var config = new ConsumerConfig
            {
                BootstrapServers = _configuration["Kafka:BootstrapServers"] ?? "localhost:9092",
                GroupId = "user-management-service-cache-consumer",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            _consumer = new ConsumerBuilder<string, byte[]>(config).Build();
            _consumer.Subscribe(new[] { "user-changes", "role-changes" });

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = _consumer.Consume(TimeSpan.FromSeconds(1));
                    if (result != null)
                    {
                        await ProcessEventAsync(result.Topic, result.Message.Value);
                        _consumer.Commit(result);
                    }
                }
                catch (ConsumeException ex)
                {
                    _logger.LogWarning(ex, "Consume error");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cache consumer error");
        }
        finally
        {
            _consumer?.Close();
        }
    }

    private async Task ProcessEventAsync(string topic, byte[] messageBytes)
    {
        using var scope = _serviceProvider.CreateScope();
        var cacheService = scope.ServiceProvider.GetRequiredService<IUserRoleCacheService>();

        try
        {
            using var doc = JsonDocument.Parse(messageBytes);
            var root = doc.RootElement;

            if (topic == "user-changes")
            {
                if (root.TryGetProperty("userId", out var userIdElement) && userIdElement.TryGetInt32(out int userId))
                {
                    var eventType = root.GetProperty("eventType").GetString();

                    if (eventType == "Deleted")
                    {
                        await cacheService.RemoveUserDisplayAsync(userId);
                        _logger.LogInformation("Removed user {UserId} from cache (Deleted event)", userId);
                    }
                    else
                    {
                        var firstName = root.TryGetProperty("firstName", out var fn) ? fn.GetString() ?? string.Empty : string.Empty;
                        var lastName = root.TryGetProperty("lastName", out var ln) ? ln.GetString() ?? string.Empty : string.Empty;
                        var email = root.TryGetProperty("email", out var em) ? em.GetString() ?? string.Empty : string.Empty;
                        var isActive = root.TryGetProperty("isActive", out var ia) ? ia.GetBoolean() : true;

                        var displayInfo = new UserDisplayInfo
                        {
                            UserId = userId,
                            FirstName = firstName,
                            LastName = lastName,
                            Email = email,
                            IsActive = isActive,
                            UpdatedAt = DateTime.UtcNow
                        };
                        await cacheService.SetUserDisplayAsync(userId, displayInfo);
                        _logger.LogInformation("Updated user {UserId} cache ({EventType})", userId, eventType);
                    }
                }
            }
            else if (topic == "role-changes")
            {
                if (root.TryGetProperty("roleId", out var roleIdElement) && roleIdElement.TryGetInt32(out int roleId))
                {
                    var eventType = root.GetProperty("eventType").GetString();

                    if (eventType == "Deleted")
                    {
                        await cacheService.RemoveRoleDisplayAsync(roleId);
                        _logger.LogInformation("Removed role {RoleId} from cache (Deleted event)", roleId);
                    }
                    else
                    {
                        var roleName = root.TryGetProperty("roleName", out var rn) ? rn.GetString() ?? string.Empty : string.Empty;
                        var displayName = root.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? string.Empty : string.Empty;
                        var isActive = root.TryGetProperty("isActive", out var ia) ? ia.GetBoolean() : true;

                        var displayInfo = new RoleDisplayInfo
                        {
                            RoleId = roleId,
                            RoleName = roleName,
                            DisplayName = displayName,
                            IsActive = isActive,
                            UpdatedAt = DateTime.UtcNow
                        };
                        await cacheService.SetRoleDisplayAsync(roleId, displayInfo);
                        _logger.LogInformation("Updated role {RoleId} cache ({EventType})", roleId, eventType);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error processing cache event from topic {Topic}", topic);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _consumer?.Close();
        await base.StopAsync(cancellationToken);
    }
}
