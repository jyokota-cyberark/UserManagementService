using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class AddFieldMappingsTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FieldMappings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.SerialColumn),
                    EntityType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SourceFieldName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TargetFieldName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    MappingType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TransformationRuleId = table.Column<int>(type: "integer", nullable: true),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    CustomExpression = table.Column<string>(type: "text", nullable: true),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FieldMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FieldMappings_TransformationRules_TransformationRuleId",
                        column: x => x.TransformationRuleId,
                        principalTable: "TransformationRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FieldMappings_EntityType",
                table: "FieldMappings",
                column: "EntityType");

            migrationBuilder.CreateIndex(
                name: "IX_FieldMappings_EntityType_TargetFieldName",
                table: "FieldMappings",
                columns: new[] { "EntityType", "TargetFieldName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FieldMappings_MappingType",
                table: "FieldMappings",
                column: "MappingType");

            migrationBuilder.CreateIndex(
                name: "IX_FieldMappings_TransformationRuleId",
                table: "FieldMappings",
                column: "TransformationRuleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FieldMappings");
        }
    }
}
