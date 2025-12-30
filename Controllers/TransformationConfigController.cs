using Microsoft.AspNetCore.Mvc;
using TransformationEngine.Integration.Services;
using TransformationEngine.Integration.Configuration;
using TransformationEngine.Integration.Models;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/transformation")]
public class TransformationConfigController : ControllerBase
{
    private readonly IIntegratedTransformationService _transformationService;
    private readonly ITransformationConfigRepository _repository;
    private readonly ILogger<TransformationConfigController> _logger;

    public TransformationConfigController(
        IIntegratedTransformationService transformationService,
        ITransformationConfigRepository repository,
        ILogger<TransformationConfigController> logger)
    {
        _transformationService = transformationService;
        _repository = repository;
        _logger = logger;
    }

    #region Configuration Management

    /// <summary>
    /// Get configuration for a specific entity type
    /// </summary>
    [HttpGet("config/{entityType}")]
    public async Task<IActionResult> GetEntityConfig(string entityType)
    {
        try
        {
            var config = await _transformationService.GetEntityConfigAsync(entityType);
            if (config == null)
            {
                return NotFound(new { error = $"Configuration for entity type '{entityType}' not found" });
            }

            return Ok(config);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving configuration for entity type {EntityType}", entityType);
            return StatusCode(500, new { error = "An error occurred while retrieving configuration" });
        }
    }

    /// <summary>
    /// Get all entity type configurations
    /// </summary>
    [HttpGet("config")]
    public async Task<IActionResult> GetAllConfigs()
    {
        try
        {
            var configs = await _repository.GetAllEntityConfigsAsync();
            return Ok(configs);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving all configurations");
            return StatusCode(500, new { error = "An error occurred while retrieving configurations" });
        }
    }

    /// <summary>
    /// Save or update entity type configuration
    /// </summary>
    [HttpPost("config")]
    public async Task<IActionResult> SaveEntityConfig([FromBody] EntityTypeConfig config)
    {
        try
        {
            await _repository.SaveEntityConfigAsync(config);
            _logger.LogInformation("Saved configuration for entity type {EntityType}", config.EntityType);
            return Ok(new { message = "Configuration saved successfully", entityType = config.EntityType });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving configuration for entity type {EntityType}", config.EntityType);
            return StatusCode(500, new { error = "An error occurred while saving configuration" });
        }
    }

    /// <summary>
    /// Delete entity type configuration
    /// </summary>
    [HttpDelete("config/{entityType}")]
    public async Task<IActionResult> DeleteEntityConfig(string entityType)
    {
        try
        {
            await _repository.DeleteEntityConfigAsync(entityType);
            _logger.LogInformation("Deleted configuration for entity type {EntityType}", entityType);
            return Ok(new { message = "Configuration deleted successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting configuration for entity type {EntityType}", entityType);
            return StatusCode(500, new { error = "An error occurred while deleting configuration" });
        }
    }

    #endregion

    #region Rule Management

    /// <summary>
    /// Get all rules for a specific entity type
    /// </summary>
    [HttpGet("rules/{entityType}")]
    public async Task<IActionResult> GetRules(string entityType)
    {
        try
        {
            var rules = await _repository.GetRulesAsync(entityType);
            return Ok(rules);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving rules for entity type {EntityType}", entityType);
            return StatusCode(500, new { error = "An error occurred while retrieving rules" });
        }
    }

    /// <summary>
    /// Get a specific rule by ID
    /// </summary>
    [HttpGet("rules/detail/{ruleId}")]
    public async Task<IActionResult> GetRule(int ruleId)
    {
        try
        {
            var rule = await _repository.GetRuleAsync(ruleId);
            if (rule == null)
            {
                return NotFound(new { error = $"Rule with ID {ruleId} not found" });
            }

            return Ok(rule);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving rule {RuleId}", ruleId);
            return StatusCode(500, new { error = "An error occurred while retrieving rule" });
        }
    }

    /// <summary>
    /// Create or update a transformation rule
    /// </summary>
    [HttpPost("rules")]
    public async Task<IActionResult> SaveRule([FromBody] TransformationRule rule)
    {
        try
        {
            var savedRule = await _repository.SaveRuleAsync(rule);
            _logger.LogInformation("Saved rule {RuleName} for entity type {EntityType}", savedRule.RuleName, savedRule.EntityType);

            // Invalidate cache for this entity type
            await _transformationService.InvalidateCacheAsync(savedRule.EntityType);

            return Ok(new { message = "Rule saved successfully", ruleId = savedRule.Id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving rule {RuleName}", rule.RuleName);
            return StatusCode(500, new { error = "An error occurred while saving rule" });
        }
    }

    /// <summary>
    /// Delete a transformation rule
    /// </summary>
    [HttpDelete("rules/{ruleId}")]
    public async Task<IActionResult> DeleteRule(int ruleId)
    {
        try
        {
            var rule = await _repository.GetRuleAsync(ruleId);
            if (rule == null)
            {
                return NotFound(new { error = $"Rule with ID {ruleId} not found" });
            }

            await _repository.DeleteRuleAsync(ruleId);
            await _transformationService.InvalidateCacheAsync(rule.EntityType);

            _logger.LogInformation("Deleted rule {RuleId}", ruleId);
            return Ok(new { message = "Rule deleted successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting rule {RuleId}", ruleId);
            return StatusCode(500, new { error = "An error occurred while deleting rule" });
        }
    }

    #endregion

    #region Job Queue Management

    /// <summary>
    /// Get queued transformation jobs
    /// </summary>
    [HttpGet("queue")]
    public async Task<IActionResult> GetQueuedJobs([FromQuery] string? entityType = null, [FromQuery] int limit = 50)
    {
        try
        {
            var jobs = await _repository.GetPendingJobsAsync(limit);

            if (!string.IsNullOrEmpty(entityType))
            {
                jobs = jobs.Where(j => j.EntityType.Equals(entityType, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            return Ok(jobs);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving queued jobs");
            return StatusCode(500, new { error = "An error occurred while retrieving queued jobs" });
        }
    }

    /// <summary>
    /// Get queued job count
    /// </summary>
    [HttpGet("queue/count")]
    public async Task<IActionResult> GetQueuedJobCount([FromQuery] string? entityType = null)
    {
        try
        {
            var count = await _repository.GetQueuedJobCountAsync(entityType);
            return Ok(new { count, entityType = entityType ?? "all" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving queued job count");
            return StatusCode(500, new { error = "An error occurred while retrieving job count" });
        }
    }

    /// <summary>
    /// Process queued jobs manually
    /// </summary>
    [HttpPost("queue/process")]
    public async Task<IActionResult> ProcessQueuedJobs()
    {
        try
        {
            var processedCount = await _transformationService.ProcessQueuedJobsAsync();
            _logger.LogInformation("Manually processed {Count} queued jobs", processedCount);
            return Ok(new { message = $"Processed {processedCount} jobs", count = processedCount });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing queued jobs");
            return StatusCode(500, new { error = "An error occurred while processing queued jobs" });
        }
    }

    #endregion

    #region History & Statistics

    /// <summary>
    /// Get transformation history
    /// </summary>
    [HttpGet("history")]
    public async Task<IActionResult> GetHistory(
        [FromQuery] string? entityType = null,
        [FromQuery] int? entityId = null,
        [FromQuery] int limit = 100)
    {
        try
        {
            var history = await _repository.GetHistoryAsync(entityType, entityId, limit);
            return Ok(history);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving transformation history");
            return StatusCode(500, new { error = "An error occurred while retrieving history" });
        }
    }

    /// <summary>
    /// Get transformation statistics
    /// </summary>
    [HttpGet("statistics")]
    public async Task<IActionResult> GetStatistics([FromQuery] string? entityType = null)
    {
        try
        {
            var stats = await _transformationService.GetStatisticsAsync(entityType);
            return Ok(stats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving transformation statistics");
            return StatusCode(500, new { error = "An error occurred while retrieving statistics" });
        }
    }

    #endregion

    #region Health & Cache Management

    /// <summary>
    /// Check transformation service health
    /// </summary>
    [HttpGet("health")]
    public async Task<IActionResult> GetHealth()
    {
        try
        {
            var isHealthy = await _transformationService.IsHealthyAsync();
            return Ok(new
            {
                healthy = isHealthy,
                status = isHealthy ? "healthy" : "unhealthy",
                timestamp = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking transformation health");
            return StatusCode(500, new { error = "An error occurred while checking health" });
        }
    }

    /// <summary>
    /// Invalidate cache for a specific entity type
    /// </summary>
    [HttpPost("cache/invalidate/{entityType}")]
    public async Task<IActionResult> InvalidateCache(string entityType)
    {
        try
        {
            await _transformationService.InvalidateCacheAsync(entityType);
            _logger.LogInformation("Cache invalidated for entity type {EntityType}", entityType);
            return Ok(new { message = $"Cache invalidated for {entityType}" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error invalidating cache for entity type {EntityType}", entityType);
            return StatusCode(500, new { error = "An error occurred while invalidating cache" });
        }
    }

    /// <summary>
    /// Invalidate all caches
    /// </summary>
    [HttpPost("cache/invalidate-all")]
    public async Task<IActionResult> InvalidateAllCaches()
    {
        try
        {
            await _transformationService.InvalidateAllCachesAsync();
            _logger.LogInformation("All caches invalidated");
            return Ok(new { message = "All caches invalidated" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error invalidating all caches");
            return StatusCode(500, new { error = "An error occurred while invalidating caches" });
        }
    }

    #endregion
}
