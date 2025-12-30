using Microsoft.AspNetCore.Mvc;
using TransformationEngine.Integration.Services;
using UserManagementService.Data;

namespace UserManagementService.Controllers;

/// <summary>
/// API for orchestrating transformation jobs
/// Supports one-time and scheduled jobs across multiple execution engines
/// </summary>
[ApiController]
[Route("api/transformation-orchestration")]
public class TransformationOrchestrationController : ControllerBase
{
    private readonly IJobOrchestrationService _orchestrationService;
    private readonly ApplicationDbContext _context;
    private readonly ILogger<TransformationOrchestrationController> _logger;

    public TransformationOrchestrationController(
        IJobOrchestrationService orchestrationService,
        ApplicationDbContext context,
        ILogger<TransformationOrchestrationController> logger)
    {
        _orchestrationService = orchestrationService;
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Submit a one-time transformation job
    /// </summary>
    [HttpPost("jobs/one-time")]
    public async Task<IActionResult> SubmitOneTimeJob([FromBody] JobSubmissionRequest request)
    {
        try
        {
            var result = await _orchestrationService.SubmitOneTimeJobAsync(request);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error submitting one-time job");
            return StatusCode(500, new { error = "Error submitting job", message = ex.Message });
        }
    }

    /// <summary>
    /// Submit a scheduled transformation job
    /// </summary>
    [HttpPost("jobs/scheduled")]
    public async Task<IActionResult> SubmitScheduledJob([FromBody] ScheduledJobRequest request)
    {
        try
        {
            var result = await _orchestrationService.SubmitScheduledJobAsync(request);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error submitting scheduled job");
            return StatusCode(500, new { error = "Error submitting job", message = ex.Message });
        }
    }

    /// <summary>
    /// Get job execution status
    /// </summary>
    [HttpGet("jobs/{jobId}/status")]
    public async Task<IActionResult> GetJobStatus(string jobId)
    {
        try
        {
            var status = await _orchestrationService.GetJobStatusAsync(jobId);
            return Ok(status);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting job status for {JobId}", jobId);
            return StatusCode(500, new { error = "Error getting job status", message = ex.Message });
        }
    }

    /// <summary>
    /// Cancel a running job
    /// </summary>
    [HttpPost("jobs/{jobId}/cancel")]
    public async Task<IActionResult> CancelJob(string jobId)
    {
        try
        {
            var success = await _orchestrationService.CancelJobAsync(jobId);
            if (success)
                return Ok(new { message = "Job cancelled successfully" });

            return BadRequest(new { error = "Job could not be cancelled" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cancelling job {JobId}", jobId);
            return StatusCode(500, new { error = "Error cancelling job", message = ex.Message });
        }
    }

    /// <summary>
    /// Get available orchestration engines
    /// </summary>
    [HttpGet("engines")]
    public async Task<IActionResult> GetAvailableEngines()
    {
        try
        {
            var engines = await _orchestrationService.GetAvailableEnginesAsync();
            return Ok(engines);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting available engines");
            return StatusCode(500, new { error = "Error getting engines", message = ex.Message });
        }
    }

    /// <summary>
    /// Seed sample transformation rules for User entity
    /// </summary>
    [HttpPost("seed-sample-rules")]
    public async Task<IActionResult> SeedSampleRules()
    {
        try
        {
            await SampleTransformationRules.SeedSampleRulesAsync(_context);
            return Ok(new { message = "Sample rules seeded successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error seeding sample rules");
            return StatusCode(500, new { error = "Error seeding rules", message = ex.Message });
        }
    }
}
