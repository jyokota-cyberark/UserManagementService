using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceTestingEntities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SeedDatasets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DatasetName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Scenario = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RoleCount = table.Column<int>(type: "integer", nullable: false),
                    UserCount = table.Column<int>(type: "integer", nullable: false),
                    PermissionCount = table.Column<int>(type: "integer", nullable: false),
                    NestingDepth = table.Column<int>(type: "integer", nullable: false),
                    MaxPermissionsPerRole = table.Column<int>(type: "integer", nullable: false),
                    NestedRolePercentage = table.Column<decimal>(type: "numeric", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeedDatasets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PerformanceTestRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TestRunId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Scenario = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StartTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SeedDatasetId = table.Column<Guid>(type: "uuid", nullable: true),
                    RoleCount = table.Column<int>(type: "integer", nullable: false),
                    UserCount = table.Column<int>(type: "integer", nullable: false),
                    PermissionCount = table.Column<int>(type: "integer", nullable: false),
                    NestingDepth = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PerformanceTestRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PerformanceTestRuns_SeedDatasets_SeedDatasetId",
                        column: x => x.SeedDatasetId,
                        principalTable: "SeedDatasets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PerformanceMetrics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TestRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TotalExecutionTimeMs = table.Column<long>(type: "bigint", nullable: false),
                    TimePerBatchMs = table.Column<decimal>(type: "numeric", nullable: false),
                    ThroughputUsersPerSec = table.Column<decimal>(type: "numeric", nullable: false),
                    AffectedUserCount = table.Column<int>(type: "integer", nullable: false),
                    ProcessedUserCount = table.Column<int>(type: "integer", nullable: false),
                    FailedBatchCount = table.Column<int>(type: "integer", nullable: false),
                    CacheHitRatio = table.Column<decimal>(type: "numeric", nullable: false),
                    RoleChangeLatencyMs = table.Column<long>(type: "bigint", nullable: false),
                    AvgPermissionCalculationTimeMs = table.Column<decimal>(type: "numeric", nullable: false),
                    KafkaMessageLagMs = table.Column<long>(type: "bigint", nullable: false),
                    MemoryPeakMb = table.Column<decimal>(type: "numeric", nullable: false),
                    DatabaseQueryTimeMs = table.Column<long>(type: "bigint", nullable: false),
                    BatchSize = table.Column<int>(type: "integer", nullable: false),
                    TestMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PerformanceMetrics", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PerformanceMetrics_PerformanceTestRuns_TestRunId",
                        column: x => x.TestRunId,
                        principalTable: "PerformanceTestRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PerformanceMetrics_TestRunId",
                table: "PerformanceMetrics",
                column: "TestRunId");

            migrationBuilder.CreateIndex(
                name: "IX_PerformanceTestRuns_CorrelationId",
                table: "PerformanceTestRuns",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_PerformanceTestRuns_Scenario_CreatedAt",
                table: "PerformanceTestRuns",
                columns: new[] { "Scenario", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PerformanceTestRuns_SeedDatasetId",
                table: "PerformanceTestRuns",
                column: "SeedDatasetId");

            migrationBuilder.CreateIndex(
                name: "IX_PerformanceTestRuns_TestRunId",
                table: "PerformanceTestRuns",
                column: "TestRunId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeedDatasets_DatasetName",
                table: "SeedDatasets",
                column: "DatasetName");

            migrationBuilder.CreateIndex(
                name: "IX_SeedDatasets_Scenario_CreatedAt",
                table: "SeedDatasets",
                columns: new[] { "Scenario", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PerformanceMetrics");

            migrationBuilder.DropTable(
                name: "PerformanceTestRuns");

            migrationBuilder.DropTable(
                name: "SeedDatasets");
        }
    }
}
