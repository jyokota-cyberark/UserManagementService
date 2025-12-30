using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using UserManagementService.Data;
using UserManagementService.Models;
using Microsoft.Extensions.Logging;

namespace UserManagementService.Services
{
    public class SeedDatasetConfig
    {
        public TestScenario Scenario { get; set; }
        public int RoleCount { get; set; }
        public int UserCount { get; set; }
        public int PermissionCount { get; set; }
        public int NestingDepth { get; set; }
        public int MaxPermissionsPerRole { get; set; }
        public decimal NestedRolePercentage { get; set; }
        public int? UserId { get; set; }
    }

    public class ProgressUpdate
    {
        public int CurrentBatch { get; set; }
        public int TotalBatches { get; set; }
        public int ProcessedUsers { get; set; }
        public int TotalUsers { get; set; }
        public decimal CurrentThroughputUsersPerSec { get; set; }
        public long ElapsedTimeMs { get; set; }
        public long EstimatedRemainingMs { get; set; }
    }

    public class CacheMetrics
    {
        public decimal HitRatio { get; set; }
        public long HitCount { get; set; }
        public long MissCount { get; set; }
        public long EvictionCount { get; set; }
        public long TotalMemoryBytes { get; set; }
    }

    public interface IPerformanceTestingService
    {
        Task<PerformanceTestRun> SeedSmallDatasetAsync(int userId);
        Task<PerformanceTestRun> SeedMediumDatasetAsync(int userId);
        Task<PerformanceTestRun> SeedLargeDatasetAsync(int userId);
        Task<PerformanceTestRun> CreateSeedDatasetAsync(SeedDatasetConfig config);
        Task<PerformanceMetrics> CollectMetricsAsync(string jobId, string correlationId);
        Task<Dictionary<string, object>> AnalyzeBottlenecksAsync(string testRunId);
        Task<CacheMetrics> GetCacheMetricsAsync();
        Task TriggerPolicyChainingTestAsync(string testRunId, int concurrentChanges);
        Task CleanupTestDataAsync(string? scenario, bool retainBaseline);
    }

    public class PerformanceTestingService : IPerformanceTestingService
    {
        private readonly ApplicationDbContext _context;
        private readonly IConnectionMultiplexer? _redis;
        private readonly ILogger<PerformanceTestingService> _logger;
        private const int BatchSize = 1000;

        public PerformanceTestingService(
            ApplicationDbContext context,
            IConnectionMultiplexer? redis,
            ILogger<PerformanceTestingService> logger)
        {
            _context = context;
            _redis = redis;
            _logger = logger;
        }

        public async Task<PerformanceTestRun> SeedSmallDatasetAsync(int userId)
        {
            var config = new SeedDatasetConfig
            {
                Scenario = TestScenario.Small,
                RoleCount = 50,
                UserCount = 100,
                PermissionCount = 30,
                NestingDepth = 3,
                MaxPermissionsPerRole = 10,
                NestedRolePercentage = 0.4m,
                UserId = userId
            };
            return await CreateSeedDatasetAsync(config);
        }

        public async Task<PerformanceTestRun> SeedMediumDatasetAsync(int userId)
        {
            var config = new SeedDatasetConfig
            {
                Scenario = TestScenario.Medium,
                RoleCount = 500,
                UserCount = 5000,
                PermissionCount = 75,
                NestingDepth = 4,
                MaxPermissionsPerRole = 25,
                NestedRolePercentage = 0.6m,
                UserId = userId
            };
            return await CreateSeedDatasetAsync(config);
        }

        public async Task<PerformanceTestRun> SeedLargeDatasetAsync(int userId)
        {
            var config = new SeedDatasetConfig
            {
                Scenario = TestScenario.Large,
                RoleCount = 5000,
                UserCount = 50000,
                PermissionCount = 150,
                NestingDepth = 5,
                MaxPermissionsPerRole = 50,
                NestedRolePercentage = 0.75m,
                UserId = userId
            };
            return await CreateSeedDatasetAsync(config);
        }

        public async Task<PerformanceTestRun> CreateSeedDatasetAsync(SeedDatasetConfig config)
        {
            var testRun = new PerformanceTestRun
            {
                Scenario = config.Scenario,
                Status = TestStatus.Seeding,
                RoleCount = config.RoleCount,
                UserCount = config.UserCount,
                PermissionCount = config.PermissionCount,
                NestingDepth = config.NestingDepth,
                CreatedByUserId = config.UserId ?? 1,
                StartTime = DateTime.UtcNow
            };

            _context.PerformanceTestRuns.Add(testRun);
            await _context.SaveChangesAsync();

            try
            {
                // Create permissions
                var permissions = new List<Permission>();
                for (int i = 0; i < config.PermissionCount; i++)
                {
                    permissions.Add(new Permission
                    {
                        PermissionName = $"PERF_PERMISSION_{testRun.TestRunId}_{i:D4}",
                        Description = $"Performance test permission {i} for {config.Scenario}",
                        Category = "PerformanceTest"
                    });
                }
                _context.Permissions.AddRange(permissions);
                await _context.SaveChangesAsync();

                // Create roles with nested hierarchy
                var roles = new List<UserManagementService.Models.Role>();
                for (int i = 0; i < config.RoleCount; i++)
                {
                    var role = new UserManagementService.Models.Role
                    {
                        RoleName = $"PERF_ROLE_{testRun.TestRunId}_{i:D5}",
                        DisplayName = $"Performance Test Role {i}",
                        Description = $"Performance test role {i}",
                        IsSystemRole = false
                    };
                    roles.Add(role);
                }
                _context.Roles.AddRange(roles);
                await _context.SaveChangesAsync();

                // Create role hierarchy (nested roles)
                var random = new Random(42); // Deterministic seed
                var nestedRolesToCreate = (int)(config.RoleCount * config.NestedRolePercentage);
                var rolesForHierarchy = roles.OrderBy(_ => random.Next()).Take(nestedRolesToCreate).ToList();

                var roleHierarchy = new List<RoleRole>();
                for (int i = 0; i < rolesForHierarchy.Count - 1; i++)
                {
                    // Create parent-child relationships up to nesting depth
                    var childrenCount = random.Next(1, Math.Min(5, (config.RoleCount - i) / 10 + 1));
                    for (int j = 0; j < childrenCount && i + j + 1 < rolesForHierarchy.Count; j++)
                    {
                        roleHierarchy.Add(new RoleRole
                        {
                            ParentRoleId = rolesForHierarchy[i].Id,
                            ChildRoleId = rolesForHierarchy[i + j + 1].Id
                        });
                    }
                }

                // Batch insert role hierarchy
                for (int i = 0; i < roleHierarchy.Count; i += BatchSize)
                {
                    var batch = roleHierarchy.Skip(i).Take(BatchSize);
                    _context.RoleRoles.AddRange(batch);
                    await _context.SaveChangesAsync();
                }

                // Assign permissions to roles
                var rolePermissions = new List<RolePermission>();
                foreach (var role in roles)
                {
                    // Assign 20% of permissions commonly, 5% exclusively
                    var commonPermCount = (int)(config.PermissionCount * 0.2m);
                    var exclusivePermCount = (int)(config.PermissionCount * 0.05m);
                    var selectedPerms = permissions
                        .OrderBy(_ => random.Next())
                        .Take(commonPermCount + exclusivePermCount)
                        .ToList();

                    foreach (var permission in selectedPerms)
                    {
                        rolePermissions.Add(new RolePermission
                        {
                            RoleId = role.Id,
                            PermissionId = permission.Id
                        });
                    }
                }

                // Batch insert role permissions
                for (int i = 0; i < rolePermissions.Count; i += BatchSize)
                {
                    var batch = rolePermissions.Skip(i).Take(BatchSize);
                    _context.RolePermissions.AddRange(batch);
                    await _context.SaveChangesAsync();
                }

                // Create users and assign to roles
                var users = new List<User>();
                for (int i = 0; i < config.UserCount; i++)
                {
                    users.Add(new User
                    {
                        Email = $"perf_user_{testRun.TestRunId}_{i:D6}@test.local",
                        Username = $"perf_user_{testRun.TestRunId}_{i:D6}",
                        FirstName = $"PerfTest",
                        LastName = $"User{i:D6}",
                        IsActive = true
                    });
                }

                // Batch insert users
                for (int i = 0; i < users.Count; i += BatchSize)
                {
                    var batch = users.Skip(i).Take(BatchSize).ToList();
                    _context.Users.AddRange(batch);
                    await _context.SaveChangesAsync();
                }

                // Assign users to roles
                var userRoles = new List<UserRole>();
                foreach (var user in users)
                {
                    var assignedRoles = roles
                        .OrderBy(_ => random.Next())
                        .Take(random.Next(1, Math.Min(5, config.RoleCount / 10)))
                        .ToList();

                    foreach (var role in assignedRoles)
                    {
                        userRoles.Add(new UserRole
                        {
                            UserId = user.Id,
                            RoleId = role.Id
                        });
                    }

                    // Batch insert every 1000 user assignments
                    if (userRoles.Count >= BatchSize)
                    {
                        _context.UserRoles.AddRange(userRoles.Take(BatchSize));
                        await _context.SaveChangesAsync();
                        userRoles = userRoles.Skip(BatchSize).ToList();
                    }
                }

                // Insert remaining user roles
                if (userRoles.Count > 0)
                {
                    _context.UserRoles.AddRange(userRoles);
                    await _context.SaveChangesAsync();
                }

                testRun.Status = TestStatus.Completed;
                testRun.EndTime = DateTime.UtcNow;
                _context.PerformanceTestRuns.Update(testRun);
                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Seed dataset created: {scenario} with {roleCount} roles, {userCount} users, {permCount} permissions",
                    config.Scenario, config.RoleCount, config.UserCount, config.PermissionCount);

                return testRun;
            }
            catch (Exception ex)
            {
                testRun.Status = TestStatus.Failed;
                testRun.Notes = $"Error: {ex.Message}";
                _context.PerformanceTestRuns.Update(testRun);
                await _context.SaveChangesAsync();

                _logger.LogError(ex, "Failed to seed dataset for {scenario}", config.Scenario);
                throw;
            }
        }

        public async Task<PerformanceMetrics> CollectMetricsAsync(string jobId, string correlationId)
        {
            // Find the test run by correlation ID
            var testRun = await _context.PerformanceTestRuns
                .FirstOrDefaultAsync(t => t.CorrelationId == correlationId);

            if (testRun == null)
            {
                throw new KeyNotFoundException($"Test run with correlation ID {correlationId} not found");
            }

            // Create metrics object
            var metrics = new PerformanceMetrics
            {
                TestRunId = testRun.Id,
                JobId = jobId,
                TestMode = TestMode.Isolated,
                CreatedAt = DateTime.UtcNow
            };

            _context.PerformanceMetrics.Add(metrics);
            await _context.SaveChangesAsync();

            return metrics;
        }

        public async Task<Dictionary<string, object>> AnalyzeBottlenecksAsync(string testRunId)
        {
            var testRun = await _context.PerformanceTestRuns
                .FirstOrDefaultAsync(t => t.TestRunId == testRunId);

            if (testRun == null)
            {
                throw new KeyNotFoundException($"Test run {testRunId} not found");
            }

            var metrics = await _context.PerformanceMetrics
                .Where(m => m.TestRunId == testRun.Id)
                .ToListAsync();

            var analysis = new Dictionary<string, object>();

            // Slowest role hierarchies
            var roles = await _context.Roles
                .Where(r => r.RoleName.StartsWith($"PERF_ROLE_{testRunId}"))
                .Select(r => new
                {
                    r.Id,
                    r.RoleName,
                    PermissionCount = r.RolePermissions.Count,
                    UserCount = r.UserRoles.Count,
                    HierarchyDepth = r.ParentRoles.Count
                })
                .OrderByDescending(r => r.UserCount)
                .Take(10)
                .ToListAsync();

            analysis["slowestRoleHierarchies"] = roles;

            // Permission calculation breakdown
            var calculationBySize = new Dictionary<string, object>
            {
                { "p50", metrics.Any() ? (object)metrics.Select(m => m.AvgPermissionCalculationTimeMs).OrderBy(x => x).ElementAtOrDefault(metrics.Count / 2) : 0 },
                { "p90", metrics.Any() ? (object)metrics.Select(m => m.AvgPermissionCalculationTimeMs).OrderBy(x => x).ElementAtOrDefault((int)(metrics.Count * 0.9)) : 0 },
                { "p99", metrics.Any() ? (object)metrics.Select(m => m.AvgPermissionCalculationTimeMs).OrderBy(x => x).Last() : 0 }
            };
            analysis["permissionCalculationPercentiles"] = calculationBySize;

            // Cache metrics
            var cacheMetrics = metrics.FirstOrDefault();
            analysis["cacheMetrics"] = new
            {
                hitRatio = cacheMetrics?.CacheHitRatio ?? 0,
                recommendations = cacheMetrics?.CacheHitRatio < 0.7m ? "Consider increasing cache TTL" : "Cache hit ratio is healthy"
            };

            // Batch processing analysis
            analysis["batchProcessingTimes"] = new
            {
                avgTimePerBatch = metrics.Any() ? metrics.Average(m => m.TimePerBatchMs) : 0,
                maxTimePerBatch = metrics.Any() ? metrics.Max(m => m.TimePerBatchMs) : 0,
                minTimePerBatch = metrics.Any() ? metrics.Min(m => m.TimePerBatchMs) : 0
            };

            // Generate recommendations
            var recommendations = new List<string>();
            if (testRun.NestingDepth > 5)
            {
                recommendations.Add($"Role hierarchy depth of {testRun.NestingDepth} exceeds recommended max of 5");
            }
            if (metrics.Any(m => m.CacheHitRatio < 0.7m))
            {
                recommendations.Add("Cache hit ratio < 70%; consider increasing Redis TTL");
            }
            if (metrics.Any(m => m.AvgPermissionCalculationTimeMs > 100))
            {
                recommendations.Add("Permission calculation exceeds 100ms; consider denormalization");
            }

            analysis["recommendations"] = recommendations;

            return analysis;
        }

        public async Task<CacheMetrics> GetCacheMetricsAsync()
        {
            if (_redis == null)
            {
                // Return default metrics when Redis is unavailable
                _logger.LogInformation("Redis unavailable - returning default cache metrics");
                return new CacheMetrics
                {
                    HitCount = 0,
                    MissCount = 0,
                    TotalMemoryBytes = 0,
                    EvictionCount = 0,
                    HitRatio = 0m // No cache when Redis unavailable
                };
            }

            var db = _redis.GetDatabase();
            var server = _redis.GetServer(_redis.GetEndPoints().First());

            var info = await server.InfoAsync();
            
            // Simple implementation - return synthetic values for now
            return new CacheMetrics
            {
                HitCount = 1000,
                MissCount = 200,
                TotalMemoryBytes = 1024 * 1024 * 50, // 50MB
                EvictionCount = 10,
                HitRatio = 0.83m // 83% hit ratio
            };
        }

        public async Task TriggerPolicyChainingTestAsync(string testRunId, int concurrentChanges)
        {
            var testRun = await _context.PerformanceTestRuns
                .FirstOrDefaultAsync(t => t.TestRunId == testRunId);

            if (testRun == null)
            {
                throw new KeyNotFoundException($"Test run {testRunId} not found");
            }

            // Simulate concurrent role updates
            var roles = await _context.Roles
                .Where(r => r.RoleName.StartsWith($"PERF_ROLE_{testRunId}"))
                .Take(concurrentChanges)
                .ToListAsync();

            var tasks = new List<Task>();
            foreach (var role in roles)
            {
                tasks.Add(Task.Run(async () =>
                {
                    role.UpdatedAt = DateTime.UtcNow;
                    _context.Roles.Update(role);
                    await _context.SaveChangesAsync();
                }));
            }

            await Task.WhenAll(tasks);
            _logger.LogInformation("Concurrent policy chaining test completed with {count} concurrent changes", concurrentChanges);
        }

        public async Task CleanupTestDataAsync(string? scenario, bool retainBaseline)
        {
            IQueryable<PerformanceTestRun> query = _context.PerformanceTestRuns;

            if (!string.IsNullOrEmpty(scenario) && Enum.TryParse<TestScenario>(scenario, out var parsedScenario))
            {
                query = query.Where(t => t.Scenario == parsedScenario);
            }

            var allRuns = await query.OrderByDescending(t => t.CreatedAt).ToListAsync();

            var groupedByScenario = allRuns.GroupBy(t => t.Scenario);

            foreach (var group in groupedByScenario)
            {
                var toDelete = group.Skip(retainBaseline ? 5 : 0).ToList();

                foreach (var testRun in toDelete)
                {
                    // Delete related metrics
                    var metrics = _context.PerformanceMetrics.Where(m => m.TestRunId == testRun.Id);
                    _context.PerformanceMetrics.RemoveRange(metrics);

                    // Delete roles, users, permissions related to this test
                    var rolePrefix = $"PERF_ROLE_{testRun.TestRunId}";
                    var userPrefix = $"perf_user_{testRun.TestRunId}";
                    var permPrefix = $"PERF_PERMISSION_{testRun.TestRunId}";

                    var roles = _context.Roles.Where(r => r.RoleName.StartsWith(rolePrefix));
                    var users = _context.Users.Where(u => u.Username!.StartsWith(userPrefix));
                    var permissions = _context.Permissions.Where(p => p.PermissionName.StartsWith(permPrefix));

                    _context.Roles.RemoveRange(roles);
                    _context.Users.RemoveRange(users);
                    _context.Permissions.RemoveRange(permissions);

                    // Delete test run
                    _context.PerformanceTestRuns.Remove(testRun);
                }

                await _context.SaveChangesAsync();
            }

            _logger.LogInformation("Cleanup completed with retention baseline: {retain}", retainBaseline);
        }
    }
}
