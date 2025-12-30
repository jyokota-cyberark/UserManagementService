using Microsoft.AspNetCore.Mvc;
using TransformationEngine.Integration.Services;
using TransformationEngine.Integration.Models;
using OrchestrationEngine = TransformationEngine.Integration.Models.OrchestrationEngine;

namespace UserManagementService.Controllers;

/// <summary>
/// API for managing transformation jobs
/// </summary>
[ApiController]
[Route("api/transformation-jobs")]
public class TransformationJobsController : ControllerBase
{
    private readonly IJobQueueManagementService _jobService;
    private readonly ILogger<TransformationJobsController> _logger;

    public TransformationJobsController(
        IJobQueueManagementService jobService,
        ILogger<TransformationJobsController> logger)
    {
        _jobService = jobService;
        _logger = logger;
    }

    /// <summary>
    /// Get paginated job list with optional filters
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetJobs(
        [FromQuery] string? status = null,
        [FromQuery] string? entityType = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        try
        {
            JobStatus? jobStatus = null;
            if (!string.IsNullOrEmpty(status) && Enum.TryParse<JobStatus>(status, out var parsed))
            {
                jobStatus = parsed;
            }

            var result = await _jobService.GetJobsAsync(jobStatus, entityType, page, pageSize);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting jobs");
            return StatusCode(500, new { error = "Error getting jobs", message = ex.Message });
        }
    }

    /// <summary>
    /// Get job by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetJob(int id)
    {
        try
        {
            var job = await _jobService.GetJobByIdAsync(id);
            if (job == null)
                return NotFound(new { error = "Job not found" });

            return Ok(job);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting job {JobId}", id);
            return StatusCode(500, new { error = "Error getting job", message = ex.Message });
        }
    }

    /// <summary>
    /// Get job statistics
    /// </summary>
    [HttpGet("statistics")]
    public async Task<IActionResult> GetStatistics()
    {
        try
        {
            var stats = await _jobService.GetStatisticsAsync();
            return Ok(stats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting job statistics");
            return StatusCode(500, new { error = "Error getting statistics", message = ex.Message });
        }
    }

    /// <summary>
    /// Trigger manual job processing
    /// </summary>
    [HttpPost("process")]
    public async Task<IActionResult> ProcessJobs([FromQuery] int batchSize = 10)
    {
        try
        {
            var result = await _jobService.ProcessJobsAsync(batchSize);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing jobs");
            return StatusCode(500, new { error = "Error processing jobs", message = ex.Message });
        }
    }

    /// <summary>
    /// Cancel a pending job
    /// </summary>
    [HttpPost("{id}/cancel")]
    public async Task<IActionResult> CancelJob(int id)
    {
        try
        {
            var success = await _jobService.CancelJobAsync(id);
            if (!success)
                return BadRequest(new { error = "Job cannot be cancelled" });

            return Ok(new { message = "Job cancelled successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cancelling job {JobId}", id);
            return StatusCode(500, new { error = "Error cancelling job", message = ex.Message });
        }
    }

    /// <summary>
    /// Retry a failed job
    /// </summary>
    [HttpPost("{id}/retry")]
    public async Task<IActionResult> RetryJob(int id)
    {
        try
        {
            var success = await _jobService.RetryJobAsync(id);
            if (!success)
                return BadRequest(new { error = "Job cannot be retried" });

            return Ok(new { message = "Job queued for retry" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrying job {JobId}", id);
            return StatusCode(500, new { error = "Error retrying job", message = ex.Message });
        }
    }

    /// <summary>
    /// Cleanup old jobs
    /// </summary>
    [HttpPost("cleanup")]
    public async Task<IActionResult> CleanupJobs([FromQuery] int olderThanDays = 30)
    {
        try
        {
            var count = await _jobService.CleanupOldJobsAsync(olderThanDays);
            return Ok(new { message = $"Cleaned up {count} old jobs" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cleaning up jobs");
            return StatusCode(500, new { error = "Error cleaning up jobs", message = ex.Message });
        }
    }

    /// <summary>
    /// Delete a specific job by ID (removes from queue)
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteJob(int id)
    {
        try
        {
            var job = await _jobService.GetJobByIdAsync(id);
            if (job == null)
                return NotFound(new { error = $"Job {id} not found" });

            // Cannot delete processing jobs
            if (job.Status == JobStatus.Processing)
                return BadRequest(new { error = "Cannot delete a processing job" });

            var success = await _jobService.DeleteJobAsync(id);
            if (!success)
                return BadRequest(new { error = "Failed to delete job from queue" });

            _logger.LogInformation("Job {JobId} deleted from queue successfully", id);
            return Ok(new { message = $"Job {id} deleted from queue successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting job {JobId}", id);
            return StatusCode(500, new { error = "Error deleting job", details = ex.Message });
        }
    }

    /// <summary>
    /// Delete all jobs from the queue (except processing jobs)
    /// </summary>
    [HttpDelete("delete-all")]
    public async Task<IActionResult> DeleteAllJobs()
    {
        try
        {
            _logger.LogWarning("Delete all jobs requested");

            var deletedCount = await _jobService.DeleteAllJobsAsync();

            _logger.LogInformation("Deleted {Count} jobs from queue", deletedCount);
            return Ok(new { deletedCount, message = $"Successfully deleted {deletedCount} job(s) from queue" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting all jobs");
            return StatusCode(500, new { error = "Error deleting all jobs", details = ex.Message });
        }
    }

    // ========== Orchestration Dashboard Endpoints ==========

    /// <summary>
    /// Get orchestration statistics (all engines)
    /// </summary>
    [HttpGet("orchestration/statistics")]
    public async Task<IActionResult> GetOrchestrationStatistics()
    {
        try
        {
            var stats = new
            {
                TotalJobs = await _jobService.GetTotalJobsCountAsync(),
                ActiveJobs = await _jobService.GetActiveJobsCountAsync(),
                CompletedLast24h = await _jobService.GetCompletedJobsCountAsync(TimeSpan.FromHours(24)),
                FailedLast24h = await _jobService.GetFailedJobsCountAsync(TimeSpan.FromHours(24)),
                AvgDurationMs = await _jobService.GetAverageDurationAsync(TimeSpan.FromHours(24)),
                ByEngine = await _jobService.GetJobCountsByEngineAsync()
            };
            return Ok(stats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting orchestration statistics");
            return StatusCode(500, new { error = "Error getting orchestration statistics", message = ex.Message });
        }
    }

    /// <summary>
    /// Get jobs filtered by orchestration engine
    /// </summary>
    [HttpGet("by-engine/{engine}")]
    public async Task<IActionResult> GetJobsByEngine(
        string engine,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        try
        {
            if (!Enum.TryParse<OrchestrationEngine>(engine, true, out var engineType))
                return BadRequest(new { error = "Invalid engine type" });

            var result = await _jobService.GetJobsByEngineAsync(engineType, page, pageSize);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting jobs by engine {Engine}", engine);
            return StatusCode(500, new { error = "Error getting jobs by engine", message = ex.Message });
        }
    }

    /// <summary>
    /// Get engine health status
    /// </summary>
    [HttpGet("orchestration/engines/health")]
    public async Task<IActionResult> GetEnginesHealth()
    {
        try
        {
            var health = new
            {
                LocalQueue = await _jobService.GetEngineHealthAsync(OrchestrationEngine.LocalQueue),
                Hangfire = await _jobService.GetEngineHealthAsync(OrchestrationEngine.Hangfire),
                Airflow = await _jobService.GetEngineHealthAsync(OrchestrationEngine.Airflow),
                Spark = await _jobService.GetEngineHealthAsync(OrchestrationEngine.Spark)
            };
            return Ok(health);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting engines health");
            return StatusCode(500, new { error = "Error getting engines health", message = ex.Message });
        }
    }
}
