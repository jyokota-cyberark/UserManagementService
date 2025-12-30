using System;
using System.Collections.Generic;

namespace UserManagementService.Models
{
    public class SeedDataset
    {
        public Guid Id { get; set; }
        public string DatasetName { get; set; } = "";
        public TestScenario Scenario { get; set; }
        public int RoleCount { get; set; }
        public int UserCount { get; set; }
        public int PermissionCount { get; set; }
        public int NestingDepth { get; set; }
        public int MaxPermissionsPerRole { get; set; }
        public decimal NestedRolePercentage { get; set; }            // 0-1 decimal
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        public virtual ICollection<PerformanceTestRun> TestRuns { get; set; } = new List<PerformanceTestRun>();
    }
}
