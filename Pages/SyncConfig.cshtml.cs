using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class SyncConfigModel : PageModel
{
    private readonly IConfigService _configService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SyncConfigModel> _logger;
    private readonly IKafkaProducerService _kafkaProducerService;

    public SyncConfigModel(
        IConfigService configService,
        IConfiguration configuration,
        ILogger<SyncConfigModel> logger,
        IKafkaProducerService kafkaProducerService)
    {
        _configService = configService;
        _configuration = configuration;
        _logger = logger;
        _kafkaProducerService = kafkaProducerService;
    }

    [BindProperty]
    public string SyncStrategy { get; set; } = "Kafka";

    [BindProperty]
    public string KafkaBootstrapServers { get; set; } = string.Empty;

    [BindProperty]
    public string KafkaTopic { get; set; } = string.Empty;

    [BindProperty]
    public bool KafkaEnabled { get; set; } = true;

    [BindProperty]
    public string SerializationFormat { get; set; } = "json";

    [BindProperty]
    public bool UseSchemaRegistry { get; set; } = false;

    [BindProperty]
    public string SchemaRegistryProvider { get; set; } = "None";

    [BindProperty]
    public string SchemaRegistryUrl { get; set; } = "http://localhost:8081";

    [BindProperty]
    public string? ConfluentApiKey { get; set; }

    [BindProperty]
    public string? ConfluentApiSecret { get; set; }

    [BindProperty]
    public string AwsGlueRegistryName { get; set; } = "inventory-schemas";

    [BindProperty]
    public string AwsGlueRegion { get; set; } = "us-east-1";

    [BindProperty]
    public string JobRepositoryMode { get; set; } = "InMemory";

    public string? StatusMessage { get; set; }
    public bool IsSuccess { get; set; }

    // Current configuration values
    public string CurrentSyncStrategy { get; set; } = string.Empty;
    public string CurrentKafkaBootstrapServers { get; set; } = string.Empty;
    public string CurrentKafkaTopic { get; set; } = string.Empty;
    public string CurrentKafkaRole { get; set; } = string.Empty;
    public string CurrentSerializationFormat { get; set; } = "json";
    public bool CurrentUseSchemaRegistry { get; set; } = false;
    public string CurrentSchemaRegistryProvider { get; set; } = "None";
    public string CurrentSchemaRegistryUrl { get; set; } = "http://localhost:8081";
    public string CurrentAwsGlueRegistryName { get; set; } = "inventory-schemas";
    public string CurrentAwsGlueRegion { get; set; } = "us-east-1";
    public string CurrentJobRepositoryMode { get; set; } = "InMemory";

    // Kafka status
    public bool IsKafkaConfigured { get; set; }
    public DateTime? LastSuccessfulPublish { get; set; }
    public DateTime? LastFailedPublish { get; set; }
    public string KafkaStatusMessage { get; set; } = string.Empty;

    public async Task OnGetAsync()
    {
        // Load current configuration from database (with fallback to appsettings.json)
        CurrentSyncStrategy = await _configService.GetValueAsync("Sync.Strategy") ?? "Kafka";
        CurrentKafkaBootstrapServers = await _configService.GetValueAsync("Kafka.BootstrapServers") ?? "localhost:9092";
        CurrentKafkaTopic = await _configService.GetValueAsync("Kafka.Topic") ?? "user-changes";
        CurrentKafkaRole = await _configService.GetValueAsync("Kafka.Role") ?? "Producer";
        CurrentSerializationFormat = await _configService.GetValueAsync("Kafka.Serialization.Format") ?? 
            _configuration["Kafka:Serialization:Format"] ?? "json";
        var useSchemaRegistryValue = await _configService.GetValueAsync("Kafka.Serialization.UseSchemaRegistry") ?? 
            _configuration["Kafka:Serialization:UseSchemaRegistry"] ?? "false";
        CurrentUseSchemaRegistry = bool.Parse(useSchemaRegistryValue);
        
        // Load schema registry configuration
        CurrentSchemaRegistryProvider = await _configService.GetValueAsync("SchemaRegistry.Provider") ?? 
            _configuration["SchemaRegistry:Provider"] ?? "None";
        CurrentSchemaRegistryUrl = await _configService.GetValueAsync("SchemaRegistry.Url") ?? 
            _configuration["SchemaRegistry:Url"] ?? "http://localhost:8081";
        CurrentAwsGlueRegistryName = await _configService.GetValueAsync("SchemaRegistry.AwsGlue.RegistryName") ?? 
            _configuration["SchemaRegistry:AwsGlue:RegistryName"] ?? "inventory-schemas";
        CurrentAwsGlueRegion = await _configService.GetValueAsync("SchemaRegistry.AwsGlue.Region") ?? 
            _configuration["SchemaRegistry:AwsGlue:Region"] ?? "us-east-1";
        CurrentJobRepositoryMode = await _configService.GetValueAsync("Transformation.JobRepositoryMode") ?? 
            _configuration["Transformation:JobRepositoryMode"] ?? "InMemory";

        // Initialize form with current values
        SyncStrategy = CurrentSyncStrategy;
        KafkaBootstrapServers = CurrentKafkaBootstrapServers;
        KafkaTopic = CurrentKafkaTopic;
        SerializationFormat = CurrentSerializationFormat;
        UseSchemaRegistry = CurrentUseSchemaRegistry;
        SchemaRegistryProvider = CurrentSchemaRegistryProvider;
        SchemaRegistryUrl = CurrentSchemaRegistryUrl;
        AwsGlueRegistryName = CurrentAwsGlueRegistryName;
        AwsGlueRegion = CurrentAwsGlueRegion;
        JobRepositoryMode = CurrentJobRepositoryMode;
        
        // Check if Kafka is enabled in sync strategy
        var kafkaEnabled = CurrentSyncStrategy.Equals("Kafka", StringComparison.OrdinalIgnoreCase) ||
                          CurrentSyncStrategy.Equals("All", StringComparison.OrdinalIgnoreCase) ||
                          CurrentSyncStrategy.Equals("Fallback", StringComparison.OrdinalIgnoreCase);
        
        // Only enable Kafka toggle if Kafka is in the strategy
        KafkaEnabled = kafkaEnabled && CurrentKafkaRole == "Producer";

        // Get Kafka producer status
        IsKafkaConfigured = _kafkaProducerService.IsKafkaConfigured;
        LastSuccessfulPublish = _kafkaProducerService.LastSuccessfulPublish;
        LastFailedPublish = _kafkaProducerService.LastFailedPublish;

        if (!kafkaEnabled)
        {
            KafkaStatusMessage = "Disabled - Not in sync flow";
            IsKafkaConfigured = false;
        }
        else if (LastSuccessfulPublish.HasValue)
        {
            var timeSinceSuccess = DateTime.UtcNow - LastSuccessfulPublish.Value;
            if (timeSinceSuccess.TotalMinutes < 1)
            {
                KafkaStatusMessage = "Active - Recent publish successful";
            }
            else if (timeSinceSuccess.TotalHours < 1)
            {
                KafkaStatusMessage = $"Active - Last publish {(int)timeSinceSuccess.TotalMinutes}m ago";
            }
            else
            {
                KafkaStatusMessage = $"Active - Last publish {(int)timeSinceSuccess.TotalHours}h ago";
            }
        }
        else if (LastFailedPublish.HasValue)
        {
            KafkaStatusMessage = "Error - Last publish failed";
        }
        else
        {
            KafkaStatusMessage = "Ready - No events published yet";
        }
    }

    public async Task<IActionResult> OnPostAsync()
    {
        try
        {
            _logger.LogInformation("Sync configuration update requested - Strategy: {Strategy}, Kafka: {Enabled}", 
                SyncStrategy, KafkaEnabled);

            // Validate configuration
            if (string.IsNullOrWhiteSpace(KafkaBootstrapServers))
            {
                StatusMessage = "Kafka Bootstrap Servers cannot be empty";
                IsSuccess = false;
                return Page();
            }

            if (string.IsNullOrWhiteSpace(KafkaTopic))
            {
                StatusMessage = "Kafka Topic cannot be empty";
                IsSuccess = false;
                return Page();
            }

            // Save configuration to database
            await _configService.SetValueAsync("Sync.Strategy", SyncStrategy);
            await _configService.SetValueAsync("Kafka.BootstrapServers", KafkaBootstrapServers);
            await _configService.SetValueAsync("Kafka.Topic", KafkaTopic);
            await _configService.SetValueAsync("Kafka.Role", KafkaEnabled ? "Producer" : "Disabled");
            await _configService.SetValueAsync("Kafka.Enabled", KafkaEnabled.ToString().ToLower());
            
            // Save serialization configuration
            await _configService.SetValueAsync("Kafka.Serialization.Format", SerializationFormat);
            await _configService.SetValueAsync("Kafka.Serialization.UseSchemaRegistry", UseSchemaRegistry.ToString().ToLower());
            
            // Save schema registry configuration
            await _configService.SetValueAsync("SchemaRegistry.Provider", SchemaRegistryProvider);
            await _configService.SetValueAsync("SchemaRegistry.Url", SchemaRegistryUrl);
            await _configService.SetValueAsync("SchemaRegistry.AwsGlue.RegistryName", AwsGlueRegistryName);
            await _configService.SetValueAsync("SchemaRegistry.AwsGlue.Region", AwsGlueRegion);
            
            // Save transformation job repository mode (hot-swappable!)
            await _configService.SetValueAsync("Transformation.JobRepositoryMode", JobRepositoryMode);
            _logger.LogInformation("Job repository mode set to: {Mode}", JobRepositoryMode);
            
            // Save Confluent credentials if provided
            if (!string.IsNullOrWhiteSpace(ConfluentApiKey))
            {
                await _configService.SetValueAsync("SchemaRegistry.ApiKey", ConfluentApiKey);
            }
            if (!string.IsNullOrWhiteSpace(ConfluentApiSecret))
            {
                await _configService.SetValueAsync("SchemaRegistry.ApiSecret", ConfluentApiSecret);
            }

            StatusMessage = "✅ Configuration saved to database! Changes to bootstrap servers, topic, serialization, schema registry, and job repository mode will take effect on the next operation (hot reload enabled).";
            IsSuccess = true;

            _logger.LogInformation("Sync configuration saved to database - Strategy: {Strategy}, Kafka Enabled: {Enabled}", 
                SyncStrategy, KafkaEnabled);

            // Reload current configuration for display
            await OnGetAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"❌ Error saving configuration: {ex.Message}";
            IsSuccess = false;
            _logger.LogError(ex, "Error saving sync configuration");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostTestKafkaConnectionAsync()
    {
        try
        {
            // Get Kafka servers from database configuration
            var servers = await _configService.GetValueAsync("Kafka.BootstrapServers") ?? "localhost:9092";
            
            _logger.LogInformation("Testing Kafka connection to {Servers}", servers);
            
            StatusMessage = $"Kafka connection test would connect to: {servers}. " +
                          "In production, this would verify the connection and topic accessibility.";
            IsSuccess = true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Kafka connection test failed: {ex.Message}";
            IsSuccess = false;
            _logger.LogError(ex, "Kafka connection test failed");
        }

        await OnGetAsync();
        return Page();
    }
}
