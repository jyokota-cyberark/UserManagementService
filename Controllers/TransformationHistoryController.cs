using Microsoft.AspNetCore.Mvc;
using TransformationEngine.Integration.Services;

namespace UserManagementService.Controllers;

/// <summary>
/// API for querying transformation history
/// </summary>
[ApiController]
[Route("api/transformation-history")]
public class TransformationHistoryController : ControllerBase
{
    private readonly IHistoryQueryService _historyService;
    private readonly ILogger<TransformationHistoryController> _logger;

    public TransformationHistoryController(
        IHistoryQueryService historyService,
        ILogger<TransformationHistoryController> logger)
    {
        _historyService = historyService;
        _logger = logger;
    }

    /// <summary>
    /// Get paginated history with optional filters
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetHistory(
        [FromQuery] string? entityType = null,
        [FromQuery] bool? success = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        try
        {
            var result = await _historyService.GetHistoryAsync(
                entityType, success, startDate, endDate, page, pageSize);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting history");
            return StatusCode(500, new { error = "Error getting history", message = ex.Message });
        }
    }

    /// <summary>
    /// Get history for specific entity
    /// </summary>
    [HttpGet("entity/{entityType}/{entityId}")]
    public async Task<IActionResult> GetEntityHistory(string entityType, int entityId)
    {
        try
        {
            var history = await _historyService.GetEntityHistoryAsync(entityType, entityId);
            return Ok(history);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting entity history");
            return StatusCode(500, new { error = "Error getting entity history", message = ex.Message });
        }
    }

    /// <summary>
    /// Get transformation statistics
    /// </summary>
    [HttpGet("statistics")]
    public async Task<IActionResult> GetStatistics(
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null)
    {
        try
        {
            var stats = await _historyService.GetStatisticsAsync(startDate, endDate);
            return Ok(stats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting statistics");
            return StatusCode(500, new { error = "Error getting statistics", message = ex.Message });
        }
    }

    /// <summary>
    /// Get recent errors
    /// </summary>
    [HttpGet("errors")]
    public async Task<IActionResult> GetRecentErrors([FromQuery] int limit = 50)
    {
        try
        {
            var errors = await _historyService.GetRecentErrorsAsync(limit);
            return Ok(errors);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting recent errors");
            return StatusCode(500, new { error = "Error getting errors", message = ex.Message });
        }
    }

    /// <summary>
    /// Cleanup old history
    /// </summary>
    [HttpPost("cleanup")]
    public async Task<IActionResult> CleanupHistory([FromQuery] int olderThanDays = 90)
    {
        try
        {
            var count = await _historyService.CleanupOldHistoryAsync(olderThanDays);
            return Ok(new { message = $"Cleaned up {count} old history records" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cleaning up history");
            return StatusCode(500, new { error = "Error cleaning up history", message = ex.Message });
        }
    }
}
