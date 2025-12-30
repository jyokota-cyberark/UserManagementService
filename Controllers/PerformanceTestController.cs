using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Models;
using UserManagementService.Services;
using UserManagementService.Data;

namespace UserManagementService.Controllers
{
    [ApiController]
    [Route("api/perf-tests")]
    [Authorize(Roles = "Administrators")]
    public class PerformanceTestController : ControllerBase
    {
        private readonly IPerformanceTestingService _testingService;
        private readonly IBottleneckAnalysisService _analysisService;
        private readonly ILogger<PerformanceTestController> _logger;
        private readonly ApplicationDbContext _context;

        public PerformanceTestController(
            IPerformanceTestingService testingService,
            IBottleneckAnalysisService analysisService,
            ILogger<PerformanceTestController> logger,
            ApplicationDbContext context)
        {
            _testingService = testingService;
            _analysisService = analysisService;
            _logger = logger;
            _context = context;
        }

        [HttpPost("seed/small")]
        public async Task<IActionResult> SeedSmallDataset()
        {
            try
            {
                var userId = GetCurrentUserId();
                var testRun = await _testingService.SeedSmallDatasetAsync(userId);

                return Ok(new
                {
                    testRunId = testRun.TestRunId,
                    status = testRun.Status.ToString(),
                    estimatedTime = 30,
                    scenario = testRun.Scenario.ToString()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error seeding small dataset");
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("seed/medium")]
        public async Task<IActionResult> SeedMediumDataset()
        {
            try
            {
                var userId = GetCurrentUserId();
                var testRun = await _testingService.SeedMediumDatasetAsync(userId);

                return Ok(new
                {
                    testRunId = testRun.TestRunId,
                    status = testRun.Status.ToString(),
                    estimatedTime = 120,
                    scenario = testRun.Scenario.ToString()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error seeding medium dataset");
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("seed/large")]
        public async Task<IActionResult> SeedLargeDataset()
        {
            try
            {
                var userId = GetCurrentUserId();
                var testRun = await _testingService.SeedLargeDatasetAsync(userId);

                return Ok(new
                {
                    testRunId = testRun.TestRunId,
                    status = testRun.Status.ToString(),
                    estimatedTime = 300,
                    scenario = testRun.Scenario.ToString()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error seeding large dataset");
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("run/{testRunId}")]
        public async Task<IActionResult> RunTest(string testRunId, [FromBody] RunTestRequest request)
        {
            try
            {
                var testRun = _context.PerformanceTestRuns
                    .FirstOrDefault(t => t.TestRunId == testRunId);

                if (testRun == null)
                {
                    return NotFound(new { error = "Test run not found" });
                }

                // Simulate Hangfire job submission
                var jobId = Guid.NewGuid().ToString();
                testRun.Status = TestStatus.Running;
                testRun.StartTime = DateTime.UtcNow;
                _context.PerformanceTestRuns.Update(testRun);
                await _context.SaveChangesAsync();

                // Simulate concurrent changes test if requested
                if (request.ConcurrentChanges > 0)
                {
                    await _testingService.TriggerPolicyChainingTestAsync(testRunId, request.ConcurrentChanges);
                }

                return Accepted(new
                {
                    jobId = jobId,
                    hangfireId = jobId,
                    correlationId = testRun.CorrelationId,
                    testRunId = testRunId,
                    status = "Running"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error running test {testRunId}", testRunId);
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("{testRunId}/status")]
        public async Task<IActionResult> GetTestStatus(string testRunId)
        {
            try
            {
                var testRun = _context.PerformanceTestRuns
                    .FirstOrDefault(t => t.TestRunId == testRunId);

                if (testRun == null)
                {
                    return NotFound(new { error = "Test run not found" });
                }

                var elapsedTime = (DateTime.UtcNow - testRun.StartTime).TotalSeconds;

                return Ok(new
                {
                    testRunId = testRun.TestRunId,
                    status = testRun.Status.ToString(),
                    progress = new
                    {
                        current = testRun.UserCount / 2,  // Simulate progress
                        total = testRun.UserCount
                    },
                    elapsedSeconds = (int)elapsedTime,
                    errors = new List<string>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting test status for {testRunId}", testRunId);
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("{testRunId}/results")]
        public async Task<IActionResult> GetTestResults(string testRunId)
        {
            try
            {
                var testRun = _context.PerformanceTestRuns
                    .Include(t => t.Metrics)
                    .FirstOrDefault(t => t.TestRunId == testRunId);

                if (testRun == null)
                {
                    return NotFound(new { error = "Test run not found" });
                }

                var metrics = testRun.Metrics.FirstOrDefault();
                var bottlenecks = await _analysisService.AnalyzeAsync(testRunId);

                return Ok(new
                {
                    testRunId = testRun.TestRunId,
                    scenario = testRun.Scenario.ToString(),
                    status = testRun.Status.ToString(),
                    metrics = new
                    {
                        totalExecutionTimeMs = metrics?.TotalExecutionTimeMs ?? 0,
                        timePerBatchMs = metrics?.TimePerBatchMs ?? 0,
                        throughputUsersPerSec = metrics?.ThroughputUsersPerSec ?? 0,
                        cacheHitRatio = metrics?.CacheHitRatio ?? 0,
                        avgPermissionCalculationTimeMs = metrics?.AvgPermissionCalculationTimeMs ?? 0,
                        memoryPeakMb = metrics?.MemoryPeakMb ?? 0,
                        databaseQueryTimeMs = metrics?.DatabaseQueryTimeMs ?? 0,
                        failedBatchCount = metrics?.FailedBatchCount ?? 0
                    },
                    bottlenecks = bottlenecks,
                    generatedAt = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting test results for {testRunId}", testRunId);
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("compare")]
        public async Task<IActionResult> CompareTestRuns([FromQuery] string? scenario, [FromQuery] int limit = 5)
        {
            try
            {
                var query = _context.PerformanceTestRuns
                    .Include(t => t.Metrics)
                    .AsQueryable();

                if (!string.IsNullOrEmpty(scenario) && Enum.TryParse<TestScenario>(scenario, out var parsedScenario))
                {
                    query = query.Where(t => t.Scenario == parsedScenario);
                }

                var testRuns = await query
                    .OrderByDescending(t => t.CreatedAt)
                    .Take(Math.Min(limit, 10))
                    .ToListAsync();

                var comparison = testRuns.Select(t => new
                {
                    testRunId = t.TestRunId,
                    scenario = t.Scenario.ToString(),
                    createdAt = t.CreatedAt,
                    metrics = t.Metrics.FirstOrDefault() != null
                        ? new
                        {
                            totalExecutionTimeMs = t.Metrics.First().TotalExecutionTimeMs,
                            throughputUsersPerSec = t.Metrics.First().ThroughputUsersPerSec,
                            cacheHitRatio = t.Metrics.First().CacheHitRatio,
                            avgPermissionCalculationTimeMs = t.Metrics.First().AvgPermissionCalculationTimeMs
                        }
                        : null
                }).ToList();

                return Ok(comparison);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error comparing test runs");
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("bottleneck-analysis/{testRunId}")]
        public async Task<IActionResult> GetBottleneckAnalysis(string testRunId)
        {
            try
            {
                var analysis = await _analysisService.AnalyzeAsync(testRunId);
                return Ok(analysis);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error analyzing bottlenecks for {testRunId}", testRunId);
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpDelete("cleanup")]
        public async Task<IActionResult> Cleanup([FromQuery] string? scenario, [FromQuery] bool retainBaseline = true)
        {
            try
            {
                await _testingService.CleanupTestDataAsync(scenario, retainBaseline);

                return Ok(new
                {
                    message = "Cleanup completed",
                    retainedBaseline = retainBaseline
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during cleanup");
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("metrics-summary")]
        public async Task<IActionResult> GetMetricsSummary()
        {
            try
            {
                var testRuns = await _context.PerformanceTestRuns
                    .Include(t => t.Metrics)
                    .ToListAsync();

                var summary = testRuns.GroupBy(t => t.Scenario).Select(g => new
                {
                    scenario = g.Key.ToString(),
                    testRunCount = g.Count(),
                    latestRun = g.OrderByDescending(t => t.CreatedAt).First().CreatedAt,
                    avgThroughputUsersPerSec = g
                        .SelectMany(t => t.Metrics)
                        .Average(m => (double)m.ThroughputUsersPerSec),
                    avgCacheHitRatio = g
                        .SelectMany(t => t.Metrics)
                        .Average(m => (double)m.CacheHitRatio)
                }).ToList();

                return Ok(summary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting metrics summary");
                return BadRequest(new { error = ex.Message });
            }
        }

        private int GetCurrentUserId()
        {
            // Extract from claims or return default
            var userIdClaim = User.FindFirst("sub") ?? User.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier");
            return int.TryParse(userIdClaim?.Value, out var userId) ? userId : 1;
        }
    }

    public class RunTestRequest
    {
        public string TestMode { get; set; } = "Isolated";
        public int ConcurrentChanges { get; set; } = 0;
    }
}
