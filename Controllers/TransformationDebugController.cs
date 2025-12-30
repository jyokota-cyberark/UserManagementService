using Microsoft.AspNetCore.Mvc;
using TransformationEngine.Integration.Services;

namespace UserManagementService.Controllers;

/// <summary>
/// API for debugging and testing transformations
/// </summary>
[ApiController]
[Route("api/transformation-debug")]
public class TransformationDebugController : ControllerBase
{
    private readonly IDebugService _debugService;
    private readonly ILogger<TransformationDebugController> _logger;

    public TransformationDebugController(
        IDebugService debugService,
        ILogger<TransformationDebugController> logger)
    {
        _debugService = debugService;
        _logger = logger;
    }

    /// <summary>
    /// Perform dry-run transformation (no persistence)
    /// </summary>
    [HttpPost("dry-run")]
    public async Task<IActionResult> DryRun([FromBody] DryRunRequest request)
    {
        try
        {
            var result = await _debugService.DryRunTransformAsync(request);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during dry-run");
            return StatusCode(500, new { error = "Error during dry-run", message = ex.Message });
        }
    }

    /// <summary>
    /// Compare raw vs transformed data
    /// </summary>
    [HttpGet("compare/{entityType}/{entityId}")]
    public async Task<IActionResult> Compare(string entityType, int entityId)
    {
        try
        {
            var result = await _debugService.CompareRawVsTransformedAsync(entityType, entityId);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error comparing data");
            return StatusCode(500, new { error = "Error comparing data", message = ex.Message });
        }
    }

    /// <summary>
    /// Test transformation rules
    /// </summary>
    [HttpPost("test-rules")]
    public async Task<IActionResult> TestRules([FromBody] RuleTestRequest request)
    {
        try
        {
            var result = await _debugService.TestRulesAsync(request);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error testing rules");
            return StatusCode(500, new { error = "Error testing rules", message = ex.Message });
        }
    }

    /// <summary>
    /// Validate transformation configuration
    /// </summary>
    [HttpGet("validate")]
    public async Task<IActionResult> ValidateConfig([FromQuery] string entityType)
    {
        try
        {
            var result = await _debugService.ValidateConfigAsync(entityType);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating config");
            return StatusCode(500, new { error = "Error validating config", message = ex.Message });
        }
    }
}
