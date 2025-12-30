using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using UserManagementService.Data;
using UserManagementService.Models;

namespace UserManagementService.Services;

/// <summary>
/// Service for managing configuration stored in the database.
/// Provides CRUD operations with fallback to appsettings.json.
/// Supports hot reload for configuration changes.
/// </summary>
public interface IConfigService
{
    Task<string?> GetValueAsync(string key);
    Task<T?> GetValueAsync<T>(string key) where T : class;
    Task SetValueAsync(string key, string value);
    Task SetValueAsync<T>(string key, T value) where T : class;
    Task<Dictionary<string, string>> GetAllAsync();
    Task<bool> ExistsAsync(string key);
    Task InitializeFromAppSettingsAsync();
    Task<BreakGlassAdminConfig> GetBreakGlassAdminConfigAsync();
    
    /// <summary>
    /// Event raised when configuration changes. Allows services to react to configuration updates.
    /// </summary>
    event EventHandler<ConfigurationChangedEventArgs>? ConfigurationChanged;
}

/// <summary>
/// Break glass admin configuration
/// </summary>
public class BreakGlassAdminConfig
{
    public int? UserId { get; set; }
    public string Description { get; set; } = "System administrator user ID for break glass access";
}

/// <summary>
/// Event arguments for configuration change notifications
/// </summary>
public class ConfigurationChangedEventArgs : EventArgs
{
    public string Key { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string NewValue { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}

public class ConfigService : IConfigService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ConfigService> _logger;
    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>
    /// Event raised when configuration changes
    /// </summary>
    public event EventHandler<ConfigurationChangedEventArgs>? ConfigurationChanged;

    public ConfigService(
        ApplicationDbContext context,
        IConfiguration configuration,
        ILogger<ConfigService> logger)
    {
        _context = context;
        _configuration = configuration;
        _logger = logger;
        _jsonOptions = new JsonSerializerOptions 
        { 
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };
    }

    /// <summary>
    /// Gets a configuration value from database, with fallback to appsettings.json
    /// </summary>
    public async Task<string?> GetValueAsync(string key)
    {
        try
        {
            var configItem = await _context.Config
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Key == key);

            if (configItem != null)
            {
                _logger.LogDebug("Configuration key '{Key}' found in database", key);
                return configItem.Value;
            }

            // Fallback to appsettings.json
            var appSettingsValue = _configuration[key.Replace(".", ":")];
            if (appSettingsValue != null)
            {
                _logger.LogDebug("Configuration key '{Key}' found in appsettings.json (fallback)", key);
                return appSettingsValue;
            }

            _logger.LogWarning("Configuration key '{Key}' not found in database or appsettings.json", key);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reading configuration key '{Key}' from database, falling back to appsettings.json", key);
            return _configuration[key.Replace(".", ":")];
        }
    }

    /// <summary>
    /// Gets a complex configuration value (deserializes from JSON)
    /// </summary>
    public async Task<T?> GetValueAsync<T>(string key) where T : class
    {
        var value = await GetValueAsync(key);
        if (string.IsNullOrEmpty(value))
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(value, _jsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Error deserializing configuration key '{Key}'", key);
            return null;
        }
    }

    /// <summary>
    /// Sets a configuration value in the database and raises configuration changed event
    /// </summary>
    public async Task SetValueAsync(string key, string value)
    {
        try
        {
            var configItem = await _context.Config.FindAsync(key);
            string? oldValue = configItem?.Value;
            
            if (configItem == null)
            {
                configItem = new ConfigItem
                {
                    Key = key,
                    Value = value,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.Config.Add(configItem);
                _logger.LogInformation("Creating new configuration key '{Key}'", key);
            }
            else
            {
                configItem.Value = value;
                configItem.UpdatedAt = DateTime.UtcNow;
                _logger.LogInformation("Updating configuration key '{Key}'", key);
            }

            await _context.SaveChangesAsync();
            
            // Raise configuration changed event for hot reload
            OnConfigurationChanged(new ConfigurationChangedEventArgs
            {
                Key = key,
                OldValue = oldValue,
                NewValue = value,
                ChangedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting configuration key '{Key}'", key);
            throw;
        }
    }
    
    /// <summary>
    /// Raises the ConfigurationChanged event
    /// </summary>
    protected virtual void OnConfigurationChanged(ConfigurationChangedEventArgs e)
    {
        _logger.LogInformation("Configuration changed: {Key} (old: {OldValue}, new: {NewValue})", 
            e.Key, e.OldValue, e.NewValue);
        ConfigurationChanged?.Invoke(this, e);
    }

    /// <summary>
    /// Sets a complex configuration value (serializes to JSON)
    /// </summary>
    public async Task SetValueAsync<T>(string key, T value) where T : class
    {
        var json = JsonSerializer.Serialize(value, _jsonOptions);
        await SetValueAsync(key, json);
    }

    /// <summary>
    /// Gets all configuration values from database
    /// </summary>
    public async Task<Dictionary<string, string>> GetAllAsync()
    {
        try
        {
            return await _context.Config
                .AsNoTracking()
                .ToDictionaryAsync(c => c.Key, c => c.Value);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reading all configuration from database");
            return new Dictionary<string, string>();
        }
    }

    /// <summary>
    /// Checks if a configuration key exists in the database
    /// </summary>
    public async Task<bool> ExistsAsync(string key)
    {
        try
        {
            return await _context.Config.AnyAsync(c => c.Key == key);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking if configuration key '{Key}' exists", key);
            return false;
        }
    }

    /// <summary>
    /// Initializes database configuration from appsettings.json (run once on first startup)
    /// </summary>
    public async Task InitializeFromAppSettingsAsync()
    {
        try
        {
            // Check if database already has configuration
            var hasConfig = await _context.Config.AnyAsync();
            if (hasConfig)
            {
                _logger.LogInformation("Configuration already exists in database, skipping initialization");
                return;
            }

            _logger.LogInformation("Initializing configuration from appsettings.json");

            // Read sync configuration from appsettings.json
            var configItems = new List<ConfigItem>();

            // Sync Strategy
            var strategy = _configuration["SyncStrategy"];
            if (!string.IsNullOrEmpty(strategy))
            {
                configItems.Add(new ConfigItem
                {
                    Key = "Sync.Strategy",
                    Value = strategy,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            // Kafka Configuration
            var kafkaBootstrapServers = _configuration["Kafka:BootstrapServers"];
            if (!string.IsNullOrEmpty(kafkaBootstrapServers))
            {
                configItems.Add(new ConfigItem
                {
                    Key = "Kafka.BootstrapServers",
                    Value = kafkaBootstrapServers,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            var kafkaTopic = _configuration["Kafka:Topic"];
            if (!string.IsNullOrEmpty(kafkaTopic))
            {
                configItems.Add(new ConfigItem
                {
                    Key = "Kafka.Topic",
                    Value = kafkaTopic,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            var kafkaRole = _configuration["Kafka:Role"];
            if (!string.IsNullOrEmpty(kafkaRole))
            {
                configItems.Add(new ConfigItem
                {
                    Key = "Kafka.Role",
                    Value = kafkaRole,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            var kafkaEnabled = _configuration["Kafka:Enabled"];
            if (!string.IsNullOrEmpty(kafkaEnabled))
            {
                configItems.Add(new ConfigItem
                {
                    Key = "Kafka.Enabled",
                    Value = kafkaEnabled,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            if (configItems.Any())
            {
                _context.Config.AddRange(configItems);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Initialized {Count} configuration items from appsettings.json", configItems.Count);
            }
            else
            {
                _logger.LogWarning("No configuration found in appsettings.json to initialize");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error initializing configuration from appsettings.json");
            throw;
        }
    }

    /// <summary>
    /// Gets the break glass admin configuration from appsettings
    /// </summary>
    public async Task<BreakGlassAdminConfig> GetBreakGlassAdminConfigAsync()
    {
        try
        {
            var config = new BreakGlassAdminConfig();
            
            // Try to get from database first
            var userIdConfig = await _context.Config.FirstOrDefaultAsync(c => c.Key == "BreakGlassAdmin:UserId");
            if (userIdConfig != null && !string.IsNullOrEmpty(userIdConfig.Value) && int.TryParse(userIdConfig.Value, out var userId))
            {
                config.UserId = userId;
            }
            else
            {
                // Fallback to appsettings.json
                var userIdStr = _configuration["BreakGlassAdmin:UserId"];
                if (!string.IsNullOrEmpty(userIdStr) && int.TryParse(userIdStr, out userId))
                    config.UserId = userId;
            }
            
            // Try to get description from database first
            var descriptionConfig = await _context.Config.FirstOrDefaultAsync(c => c.Key == "BreakGlassAdmin:Description");
            if (descriptionConfig != null && !string.IsNullOrEmpty(descriptionConfig.Value))
            {
                config.Description = descriptionConfig.Value;
            }
            else
            {
                // Fallback to appsettings.json
                var description = _configuration["BreakGlassAdmin:Description"];
                if (!string.IsNullOrEmpty(description))
                    config.Description = description;
            }
            
            _logger.LogInformation("Break glass admin configuration loaded: UserId={UserId}", config.UserId ?? 0);
            return config;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reading break glass admin configuration");
            throw;
        }
    }
}
