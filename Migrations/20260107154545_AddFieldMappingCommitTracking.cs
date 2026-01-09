using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class AddFieldMappingCommitTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CommittedAt",
                table: "FieldMappings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommittedBy",
                table: "FieldMappings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCommitted",
                table: "FieldMappings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Mark all existing mappings as committed (they were created before this feature)
            migrationBuilder.Sql(@"
                UPDATE ""FieldMappings"" 
                SET ""IsCommitted"" = true, 
                    ""CommittedAt"" = ""CreatedAt"",
                    ""CommittedBy"" = 'migration-backfill'
                WHERE ""IsCommitted"" = false;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CommittedAt",
                table: "FieldMappings");

            migrationBuilder.DropColumn(
                name: "CommittedBy",
                table: "FieldMappings");

            migrationBuilder.DropColumn(
                name: "IsCommitted",
                table: "FieldMappings");
        }
    }
}
