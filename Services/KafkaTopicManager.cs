using Confluent.Kafka;
using Confluent.Kafka.Admin;
using System.Text.Json;

namespace UserManagementService.Services;

/// <summary>
/// Manages Kafka topics from centralized configuration.
/// Ensures topics exist and match the source-of-truth configuration.
/// </summary>
public interface IKafkaTopicManager
{
    Task InitializeTopicsAsync(CancellationToken cancellationToken = default);
}

public class KafkaTopicConfiguration
{
    public List<TopicDefinition>? KafkaTopics { get; set; }
}

public class TopicDefinition
{
    public string? Name { get; set; }
    public int Partitions { get; set; } = 3;
    public short ReplicationFactor { get; set; } = 1;
    public string? Description { get; set; }
    public long RetentionMs { get; set; } = 604800000; // 7 days default
    public Dictionary<string, string>? Config { get; set; }
}

public class KafkaTopicManager : IKafkaTopicManager
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<KafkaTopicManager> _logger;
    private readonly string _configFilePath;

    public KafkaTopicManager(
        IConfiguration configuration,
        ILogger<KafkaTopicManager> logger)
    {
        _configuration = configuration;
        _logger = logger;
        
        // Look for KafkaTopicsConfiguration.json in root directory and common paths
        _configFilePath = FindConfigFile();
    }

    private string FindConfigFile()
    {
        var possiblePaths = new[]
        {
            "KafkaTopicsConfiguration.json",
            "../KafkaTopicsConfiguration.json",
            "../../KafkaTopicsConfiguration.json",
            "/Users/jason.yokota/Code/KafkaTopicsConfiguration.json"
        };

        foreach (var path in possiblePaths)
        {
            if (File.Exists(path))
            {
                _logger.LogInformation("Found KafkaTopicsConfiguration.json at: {Path}", 
                    Path.GetFullPath(path));
                return path;
            }
        }

        _logger.LogWarning("KafkaTopicsConfiguration.json not found. Topics will not be auto-created.");
        return null!;
    }

    public async Task InitializeTopicsAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_configFilePath) || !File.Exists(_configFilePath))
        {
            _logger.LogWarning("Skipping topic initialization - configuration file not found");
            return;
        }

        try
        {
            var bootstrapServers = _configuration["Kafka:BootstrapServers"] ?? "localhost:9092";
            
            var topicConfig = LoadTopicConfiguration();
            if (topicConfig?.KafkaTopics == null || topicConfig.KafkaTopics.Count == 0)
            {
                _logger.LogWarning("No topics defined in configuration");
                return;
            }

            using (var adminClient = new AdminClientBuilder(
                new AdminClientConfig { BootstrapServers = bootstrapServers }).Build())
            {
                _logger.LogInformation("Initializing Kafka topics from configuration...");

                // Get existing topics
                var metadata = adminClient.GetMetadata(TimeSpan.FromSeconds(10));
                var existingTopics = metadata.Topics.Select(t => t.Topic).ToHashSet();

                var topicsToCreate = new List<TopicSpecification>();

                foreach (var topicDef in topicConfig.KafkaTopics)
                {
                    if (string.IsNullOrEmpty(topicDef.Name))
                        continue;

                    if (existingTopics.Contains(topicDef.Name))
                    {
                        _logger.LogInformation("✓ Topic '{TopicName}' already exists", topicDef.Name);
                    }
                    else
                    {
                        _logger.LogInformation("Topic '{TopicName}' missing - will create", topicDef.Name);
                        
                        var topicSpec = new TopicSpecification
                        {
                            Name = topicDef.Name,
                            NumPartitions = topicDef.Partitions,
                            ReplicationFactor = topicDef.ReplicationFactor,
                            Configs = new Dictionary<string, string>(topicDef.Config ?? new())
                            {
                                ["retention.ms"] = topicDef.RetentionMs.ToString()
                            }
                        };

                        topicsToCreate.Add(topicSpec);
                    }
                }

                if (topicsToCreate.Count > 0)
                {
                    _logger.LogInformation("Creating {Count} missing topics...", topicsToCreate.Count);
                    
                    try
                    {
                        await adminClient.CreateTopicsAsync(topicsToCreate);
                        _logger.LogInformation("✓ Successfully created {Count} topics", topicsToCreate.Count);
                        
                        // Wait for topics to be available
                        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                    }
                    catch (CreateTopicsException ex)
                    {
                        foreach (var report in ex.Results)
                        {
                            if (report.Error.Code == ErrorCode.TopicAlreadyExists)
                            {
                                _logger.LogInformation("Topic '{TopicName}' already exists (created concurrently)", 
                                    report.Topic);
                            }
                            else
                            {
                                _logger.LogError("Failed to create topic '{TopicName}': {Error}",
                                    report.Topic, report.Error.Reason);
                            }
                        }
                    }
                }

                _logger.LogInformation("✓ Kafka topic initialization complete");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error initializing Kafka topics");
            // Don't throw - service should start even if topic init fails
            // Topics may already exist, or be created later
        }
    }

    private KafkaTopicConfiguration? LoadTopicConfiguration()
    {
        try
        {
            var json = File.ReadAllText(_configFilePath);
            var config = JsonSerializer.Deserialize<KafkaTopicConfiguration>(json);
            return config;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading topic configuration from {FilePath}", _configFilePath);
            return null;
        }
    }
}
