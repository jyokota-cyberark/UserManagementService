using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class AddUsernameToUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "Users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // Migrate existing data: generate username from email prefix (before @)
            // Convert to lowercase and handle duplicates
            migrationBuilder.Sql(@"
                WITH EmailPrefixes AS (
                    SELECT 
                        ""Id"",
                        LOWER(SPLIT_PART(""Email"", '@', 1)) as base_username,
                        ROW_NUMBER() OVER (PARTITION BY LOWER(SPLIT_PART(""Email"", '@', 1)) ORDER BY ""Id"") as rn
                    FROM ""Users""
                    WHERE ""Username"" IS NULL
                )
                UPDATE ""Users"" u
                SET ""Username"" = CASE 
                    WHEN ep.rn = 1 THEN ep.base_username
                    ELSE ep.base_username || ep.rn
                END
                FROM EmailPrefixes ep
                WHERE u.""Id"" = ep.""Id"";
            ");

            // Make Username required (NOT NULL)
            migrationBuilder.AlterColumn<string>(
                name: "Username",
                table: "Users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            // Create unique index on Username
            migrationBuilder.CreateIndex(
                name: "IX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);

            migrationBuilder.CreateTable(
                name: "RoleRoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    ParentRoleId = table.Column<int>(type: "integer", nullable: false),
                    ChildRoleId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleRoles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoleRoles_Roles_ChildRoleId",
                        column: x => x.ChildRoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RoleRoles_Roles_ParentRoleId",
                        column: x => x.ParentRoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoleRoles_ChildRoleId",
                table: "RoleRoles",
                column: "ChildRoleId");

            migrationBuilder.CreateIndex(
                name: "IX_RoleRoles_ParentRoleId_ChildRoleId",
                table: "RoleRoles",
                columns: new[] { "ParentRoleId", "ChildRoleId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Username",
                table: "Users");

            migrationBuilder.DropTable(
                name: "RoleRoles");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "Users");
        }
    }
}
