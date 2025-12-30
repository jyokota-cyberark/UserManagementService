using System;

namespace UserManagementService.Models
{
    public enum TestMode
    {
        Isolated,       // Policy service only
        EndToEnd        // Include Inventory system push
    }

    public class PerformanceMetrics
    {
        public Guid Id { get; set; }
        public Guid TestRunId { get; set; }
        public string? JobId { get; set; }                           // Hangfire job ID
        public long TotalExecutionTimeMs { get; set; }
        public decimal TimePerBatchMs { get; set; }                 // Average time per batch
        public decimal ThroughputUsersPerSec { get; set; }
        public int AffectedUserCount { get; set; }
        public int ProcessedUserCount { get; set; }
        public int FailedBatchCount { get; set; }
        public decimal CacheHitRatio { get; set; }                  // 0-1 decimal
        public long RoleChangeLatencyMs { get; set; }               // Change event to recalc trigger
        public decimal AvgPermissionCalculationTimeMs { get; set; }
        public long KafkaMessageLagMs { get; set; }                 // For E2E tests
        public decimal MemoryPeakMb { get; set; }
        public long DatabaseQueryTimeMs { get; set; }
        public int BatchSize { get; set; }
        public TestMode TestMode { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        public virtual PerformanceTestRun TestRun { get; set; } = null!;
    }
}
