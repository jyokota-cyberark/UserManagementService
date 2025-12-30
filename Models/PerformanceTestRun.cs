using System;
using System.Collections.Generic;

namespace UserManagementService.Models
{
    public enum TestScenario
    {
        Small,      // 50 roles, 100 users, 1-3 nesting
        Medium,     // 500 roles, 5K users, 2-4 nesting
        Large       // 5K roles, 50K users, 3-5 nesting
    }

    public enum TestStatus
    {
        Seeding,
        Running,
        Completed,
        Failed,
        Cancelled
    }

    public class PerformanceTestRun
    {
        public Guid Id { get; set; }
        public string TestRunId { get; set; } = Guid.NewGuid().ToString();
        public TestScenario Scenario { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime? EndTime { get; set; }
        public Guid? SeedDatasetId { get; set; }
        public int RoleCount { get; set; }
        public int UserCount { get; set; }
        public int PermissionCount { get; set; }
        public int NestingDepth { get; set; }
        public TestStatus Status { get; set; }
        public string CorrelationId { get; set; } = Guid.NewGuid().ToString();
        public int CreatedByUserId { get; set; }
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        public virtual SeedDataset? SeedDataset { get; set; }
        public virtual ICollection<PerformanceMetrics> Metrics { get; set; } = new List<PerformanceMetrics>();
    }
}
