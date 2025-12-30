using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class AddTransformationSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Add new columns to existing Users table
            migrationBuilder.AddColumn<string>(
                name: "RawData",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransformedData",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GeneratedFields",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastTransformedAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransformationMode",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Create TransformationConfig table
            migrationBuilder.CreateTable(
                name: "TransformationConfig",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    EntityType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RuleStorage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExternalApiUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    KafkaEnrichmentEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    KafkaEnrichmentConfig = table.Column<string>(type: "jsonb", nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    AllowGeneratedFieldRetransformation = table.Column<bool>(type: "boolean", nullable: false),
                    CustomSettings = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransformationConfig", x => x.Id);
                });

            // Create TransformationHistory table
            migrationBuilder.CreateTable(
                name: "TransformationHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    EntityType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EntityId = table.Column<int>(type: "integer", nullable: false),
                    Mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RulesApplied = table.Column<string>(type: "jsonb", nullable: true),
                    TransformationDuration = table.Column<long>(type: "bigint", nullable: false),
                    Success = table.Column<bool>(type: "boolean", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    UsedFallback = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransformationHistory", x => x.Id);
                });

            // Create TransformationJobQueue table
            migrationBuilder.CreateTable(
                name: "TransformationJobQueue",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    EntityType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EntityId = table.Column<int>(type: "integer", nullable: false),
                    RawData = table.Column<string>(type: "jsonb", nullable: false),
                    GeneratedFields = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextRetryAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransformationJobQueue", x => x.Id);
                });

            // Create TransformationRules table
            migrationBuilder.CreateTable(
                name: "TransformationRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    EntityType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    RuleName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RuleType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Configuration = table.Column<string>(type: "jsonb", nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CachedFromCentral = table.Column<bool>(type: "boolean", nullable: false),
                    CacheExpiry = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransformationRules", x => x.Id);
                });

            // Create indexes
            migrationBuilder.CreateIndex(
                name: "IX_TransformationConfig_EntityType",
                table: "TransformationConfig",
                column: "EntityType",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TransformationHistory_EntityType_EntityId_CreatedAt",
                table: "TransformationHistory",
                columns: new[] { "EntityType", "EntityId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TransformationJobQueue_EntityType_Status",
                table: "TransformationJobQueue",
                columns: new[] { "EntityType", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TransformationRules_EntityType_RuleName",
                table: "TransformationRules",
                columns: new[] { "EntityType", "RuleName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Drop transformation tables
            migrationBuilder.DropTable(
                name: "TransformationConfig");

            migrationBuilder.DropTable(
                name: "TransformationHistory");

            migrationBuilder.DropTable(
                name: "TransformationJobQueue");

            migrationBuilder.DropTable(
                name: "TransformationRules");

            // Remove columns from Users table
            migrationBuilder.DropColumn(
                name: "RawData",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TransformedData",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "GeneratedFields",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LastTransformedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TransformationMode",
                table: "Users");
        }
    }
}
