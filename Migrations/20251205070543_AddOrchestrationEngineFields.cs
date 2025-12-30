using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class AddOrchestrationEngineFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DurationMs",
                table: "TransformationJobQueue",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Engine",
                table: "TransformationJobQueue",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ExecutionMetadata",
                table: "TransformationJobQueue",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalJobId",
                table: "TransformationJobQueue",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAt",
                table: "TransformationJobQueue",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TransformationJobQueue_Engine",
                table: "TransformationJobQueue",
                column: "Engine");

            migrationBuilder.CreateIndex(
                name: "IX_TransformationJobQueue_ExternalJobId",
                table: "TransformationJobQueue",
                column: "ExternalJobId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TransformationJobQueue_Engine",
                table: "TransformationJobQueue");

            migrationBuilder.DropIndex(
                name: "IX_TransformationJobQueue_ExternalJobId",
                table: "TransformationJobQueue");

            migrationBuilder.DropColumn(
                name: "DurationMs",
                table: "TransformationJobQueue");

            migrationBuilder.DropColumn(
                name: "Engine",
                table: "TransformationJobQueue");

            migrationBuilder.DropColumn(
                name: "ExecutionMetadata",
                table: "TransformationJobQueue");

            migrationBuilder.DropColumn(
                name: "ExternalJobId",
                table: "TransformationJobQueue");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "TransformationJobQueue");
        }
    }
}
