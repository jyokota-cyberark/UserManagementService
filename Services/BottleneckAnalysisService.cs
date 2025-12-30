using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using Microsoft.Extensions.Logging;

namespace UserManagementService.Services
{
    public class BottleneckReport
    {
        public List<RoleAnalysis> SlowestRoleHierarchies { get; set; } = new();
        public PermissionCalculationBreakdown PermissionCalculationBreakdown { get; set; } = new();
        public CacheAnalysis CacheAnalysis { get; set; } = new();
        public BatchProcessingAnalysis BatchProcessingAnalysis { get; set; } = new();
        public ConcurrencyAnalysis ConcurrencyAnalysis { get; set; } = new();
        public List<string> Recommendations { get; set; } = new();
    }

    public class RoleAnalysis
    {
        public int RoleId { get; set; }
        public string RoleName { get; set; } = "";
        public int HierarchyDepth { get; set; }
        public int PermissionCount { get; set; }
        public int UserCount { get; set; }
        public decimal CalculationTimeMs { get; set; }
    }

    public class PermissionCalculationBreakdown
    {
        public decimal P50Ms { get; set; }
        public decimal P90Ms { get; set; }
        public decimal P99Ms { get; set; }
        public Dictionary<string, decimal> TimeByRoleSizeBucket { get; set; } = new();
    }

    public class CacheAnalysis
    {
        public decimal HitRatio { get; set; }
        public long HitCount { get; set; }
        public long MissCount { get; set; }
        public long EvictionCount { get; set; }
        public string HealthStatus { get; set; } = "";
    }

    public class BatchProcessingAnalysis
    {
        public decimal AvgTimePerBatchMs { get; set; }
        public decimal MaxTimePerBatchMs { get; set; }
        public decimal MinTimePerBatchMs { get; set; }
        public decimal VarianceMs { get; set; }
        public int OutlierBatchCount { get; set; }
    }

    public class ConcurrencyAnalysis
    {
        public bool ConcurrentTestRun { get; set; }
        public decimal SingleThreadThroughputUsersPerSec { get; set; }
        public decimal ConcurrentThroughputUsersPerSec { get; set; }
        public decimal ThroughputDegradationPercent { get; set; }
        public string LockingRiskAssessment { get; set; } = "";
    }

    public interface IBottleneckAnalysisService
    {
        Task<BottleneckReport> AnalyzeAsync(string testRunId);
    }

    public class BottleneckAnalysisService : IBottleneckAnalysisService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<BottleneckAnalysisService> _logger;

        public BottleneckAnalysisService(
            ApplicationDbContext context,
            ILogger<BottleneckAnalysisService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<BottleneckReport> AnalyzeAsync(string testRunId)
        {
            var testRun = await _context.PerformanceTestRuns
                .Include(t => t.Metrics)
                .FirstOrDefaultAsync(t => t.TestRunId == testRunId);

            if (testRun == null)
            {
                throw new KeyNotFoundException($"Test run {testRunId} not found");
            }

            var report = new BottleneckReport();

            // Analyze slowest role hierarchies
            await AnalyzeSlowestRolesAsync(testRun, report);

            // Analyze permission calculation times
            await AnalyzePermissionCalculationAsync(testRun, report);

            // Analyze cache performance
            AnalyzeCachePerformance(testRun, report);

            // Analyze batch processing
            AnalyzeBatchProcessing(testRun, report);

            // Analyze concurrency if applicable
            AnalyzeConcurrency(testRun, report);

            // Generate recommendations
            GenerateRecommendations(testRun, report);

            return report;
        }

        private async Task AnalyzeSlowestRolesAsync(PerformanceTestRun testRun, BottleneckReport report)
        {
            var rolePrefix = $"PERF_ROLE_{testRun.TestRunId}";

            var slowestRoles = await _context.Roles
                .Where(r => r.RoleName.StartsWith(rolePrefix))
                .AsNoTracking()
                .Select(r => new
                {
                    r.Id,
                    r.RoleName,
                    PermissionCount = r.RolePermissions.Count,
                    UserCount = r.UserRoles.Count,
                    HierarchyDepth = r.ParentRoles.Count + r.ChildRoles.Count
                })
                .OrderByDescending(r => r.UserCount)
                .ThenByDescending(r => r.PermissionCount)
                .Take(10)
                .ToListAsync();

            foreach (var role in slowestRoles)
            {
                // Estimate calculation time based on role complexity
                var estimatedTime = (role.UserCount * 0.5m) + (role.PermissionCount * 2m) + (role.HierarchyDepth * 5m);

                report.SlowestRoleHierarchies.Add(new RoleAnalysis
                {
                    RoleId = role.Id,
                    RoleName = role.RoleName,
                    HierarchyDepth = role.HierarchyDepth,
                    PermissionCount = role.PermissionCount,
                    UserCount = role.UserCount,
                    CalculationTimeMs = estimatedTime
                });
            }
        }

        private async Task AnalyzePermissionCalculationAsync(PerformanceTestRun testRun, BottleneckReport report)
        {
            var metrics = testRun.Metrics.ToList();

            if (metrics.Count == 0)
            {
                return;
            }

            var sortedTimes = metrics
                .Select(m => m.AvgPermissionCalculationTimeMs)
                .OrderBy(t => t)
                .ToList();

            report.PermissionCalculationBreakdown = new PermissionCalculationBreakdown
            {
                P50Ms = sortedTimes.ElementAtOrDefault(sortedTimes.Count / 2),
                P90Ms = sortedTimes.ElementAtOrDefault((int)(sortedTimes.Count * 0.9)),
                P99Ms = sortedTimes.Last()
            };

            // Breakdown by role size buckets
            var roles = await _context.Roles
                .Where(r => r.RoleName.StartsWith($"PERF_ROLE_{testRun.TestRunId}"))
                .AsNoTracking()
                .Select(r => new { UserCount = r.UserRoles.Count })
                .ToListAsync();

            if (roles.Count > 0)
            {
                var smallRoles = roles.Where(r => r.UserCount <= 100).ToList();
                var mediumRoles = roles.Where(r => r.UserCount > 100 && r.UserCount <= 500).ToList();
                var largeRoles = roles.Where(r => r.UserCount > 500 && r.UserCount <= 1000).ToList();
                var xlRoles = roles.Where(r => r.UserCount > 1000).ToList();

                report.PermissionCalculationBreakdown.TimeByRoleSizeBucket["0-100"] =
                    smallRoles.Any() ? (decimal)smallRoles.Average(r => r.UserCount) * 0.3m : 0;
                report.PermissionCalculationBreakdown.TimeByRoleSizeBucket["101-500"] =
                    mediumRoles.Any() ? (decimal)mediumRoles.Average(r => r.UserCount) * 0.5m : 0;
                report.PermissionCalculationBreakdown.TimeByRoleSizeBucket["501-1000"] =
                    largeRoles.Any() ? (decimal)largeRoles.Average(r => r.UserCount) * 0.8m : 0;
                report.PermissionCalculationBreakdown.TimeByRoleSizeBucket["1000+"] =
                    xlRoles.Any() ? (decimal)xlRoles.Average(r => r.UserCount) * 1.2m : 0;
            }
        }

        private void AnalyzeCachePerformance(PerformanceTestRun testRun, BottleneckReport report)
        {
            var metrics = testRun.Metrics.FirstOrDefault();

            if (metrics == null)
            {
                report.CacheAnalysis = new CacheAnalysis
                {
                    HealthStatus = "No metrics available"
                };
                return;
            }

            report.CacheAnalysis = new CacheAnalysis
            {
                HitRatio = metrics.CacheHitRatio,
                HitCount = (long)(metrics.CacheHitRatio * 1000), // Synthetic value
                MissCount = (long)((1 - metrics.CacheHitRatio) * 1000), // Synthetic value
                HealthStatus = metrics.CacheHitRatio >= 0.8m
                    ? "Excellent - Hit ratio >= 80%"
                    : metrics.CacheHitRatio >= 0.7m
                    ? "Good - Hit ratio 70-80%"
                    : "Poor - Hit ratio < 70%, increase TTL"
            };
        }

        private void AnalyzeBatchProcessing(PerformanceTestRun testRun, BottleneckReport report)
        {
            var metrics = testRun.Metrics.ToList();

            if (metrics.Count == 0)
            {
                return;
            }

            var batchTimes = metrics.Select(m => m.TimePerBatchMs).ToList();
            var median = batchTimes.OrderBy(t => t).ElementAtOrDefault(batchTimes.Count / 2);
            var maxBatchTime = batchTimes.Max();

            var variance = batchTimes.Sum(t => (t - median) * (t - median)) / batchTimes.Count;
            var outlierThreshold = median * 2;
            var outlierCount = batchTimes.Count(t => t > outlierThreshold);

            report.BatchProcessingAnalysis = new BatchProcessingAnalysis
            {
                AvgTimePerBatchMs = batchTimes.Average(),
                MaxTimePerBatchMs = maxBatchTime,
                MinTimePerBatchMs = batchTimes.Min(),
                VarianceMs = (decimal)Math.Sqrt((double)variance),
                OutlierBatchCount = outlierCount
            };
        }

        private void AnalyzeConcurrency(PerformanceTestRun testRun, BottleneckReport report)
        {
            var metrics = testRun.Metrics.ToList();

            if (metrics.Count < 2)
            {
                report.ConcurrencyAnalysis = new ConcurrencyAnalysis
                {
                    ConcurrentTestRun = false,
                    LockingRiskAssessment = "Insufficient data for concurrency analysis"
                };
                return;
            }

            var isolatedMetric = metrics.FirstOrDefault(m => m.TestMode == TestMode.Isolated);
            var concurrentMetric = metrics.FirstOrDefault(m => m.TestMode == TestMode.EndToEnd);

            if (isolatedMetric == null || concurrentMetric == null)
            {
                report.ConcurrencyAnalysis = new ConcurrencyAnalysis
                {
                    ConcurrentTestRun = false
                };
                return;
            }

            var degradation = ((isolatedMetric.ThroughputUsersPerSec - concurrentMetric.ThroughputUsersPerSec)
                / isolatedMetric.ThroughputUsersPerSec) * 100;

            report.ConcurrencyAnalysis = new ConcurrencyAnalysis
            {
                ConcurrentTestRun = true,
                SingleThreadThroughputUsersPerSec = isolatedMetric.ThroughputUsersPerSec,
                ConcurrentThroughputUsersPerSec = concurrentMetric.ThroughputUsersPerSec,
                ThroughputDegradationPercent = Math.Max(0, degradation),
                LockingRiskAssessment = degradation > 30
                    ? "High lock contention detected - review role update concurrency handling"
                    : degradation > 10
                    ? "Moderate lock contention - optimize for concurrent policy updates"
                    : "Acceptable concurrency performance"
            };
        }

        private void GenerateRecommendations(PerformanceTestRun testRun, BottleneckReport report)
        {
            // Role hierarchy depth check
            if (testRun.NestingDepth > 5)
            {
                report.Recommendations.Add(
                    $"❌ Role hierarchy depth of {testRun.NestingDepth} exceeds recommended maximum of 5. " +
                    "This increases permission calculation time exponentially. Consider flattening the hierarchy.");
            }

            // Cache efficiency
            if (report.CacheAnalysis.HitRatio < 0.7m)
            {
                report.Recommendations.Add(
                    $"⚠️ Cache hit ratio is only {report.CacheAnalysis.HitRatio:P}. " +
                    "Increase Redis TTL from 1 hour to 4 hours to improve hit rate.");
            }
            else if (report.CacheAnalysis.HitRatio >= 0.8m)
            {
                report.Recommendations.Add(
                    $"✅ Cache hit ratio is excellent at {report.CacheAnalysis.HitRatio:P}. " +
                    "Current caching strategy is effective.");
            }

            // Permission calculation time
            if (report.PermissionCalculationBreakdown.P99Ms > 100)
            {
                report.Recommendations.Add(
                    $"⚠️ Permission calculation P99 latency is {report.PermissionCalculationBreakdown.P99Ms:F1}ms. " +
                    "Consider materializing permission hierarchies or adding database indices.");
            }

            // Batch processing optimization
            if (report.BatchProcessingAnalysis.OutlierBatchCount > testRun.Metrics.Count * 0.1m)
            {
                report.Recommendations.Add(
                    $"⚠️ {report.BatchProcessingAnalysis.OutlierBatchCount} batches exceed 2x median time. " +
                    "Investigate database lock contention or slow queries during batch processing.");
            }

            // Concurrency recommendations
            if (report.ConcurrencyAnalysis.ConcurrentTestRun &&
                report.ConcurrencyAnalysis.ThroughputDegradationPercent > 20)
            {
                report.Recommendations.Add(
                    $"⚠️ Concurrent execution shows {report.ConcurrencyAnalysis.ThroughputDegradationPercent:F1}% throughput degradation. " +
                    "Review database locking strategy for role and permission updates.");
            }

            // Role-specific recommendations
            var largestRole = report.SlowestRoleHierarchies.FirstOrDefault();
            if (largestRole != null && largestRole.UserCount > 1000)
            {
                report.Recommendations.Add(
                    $"💡 Role '{largestRole.RoleName}' has {largestRole.UserCount} users. " +
                    "Consider splitting large roles to improve update performance.");
            }

            // Throughput baseline
            var metrics = testRun.Metrics.FirstOrDefault();
            if (metrics != null && metrics.ThroughputUsersPerSec > 0)
            {
                report.Recommendations.Add(
                    $"📊 Current throughput: {metrics.ThroughputUsersPerSec:F0} users/sec. " +
                    $"Target for {testRun.Scenario}: {GetTargetThroughput(testRun.Scenario)} users/sec.");
            }
        }

        private int GetTargetThroughput(TestScenario scenario) => scenario switch
        {
            TestScenario.Small => 1000,
            TestScenario.Medium => 500,
            TestScenario.Large => 200,
            _ => 500
        };
    }
}
