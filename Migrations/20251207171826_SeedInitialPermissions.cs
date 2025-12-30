using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserManagementService.Migrations
{
    /// <inheritdoc />
    public partial class SeedInitialPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // User Management Permissions
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "user:view", "View user information", "User", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "user:create", "Create new users", "User", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "user:edit", "Edit user information", "User", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "user:delete", "Delete users", "User", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "user:view_roles", "View user roles", "User", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "user:assign_roles", "Assign roles to users", "User", true });
            
            // Role Permissions
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "role:view", "View roles", "Role", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "role:create", "Create new roles", "Role", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "role:edit", "Edit roles", "Role", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "role:delete", "Delete roles", "Role", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "role:manage_permissions", "Manage role permissions", "Role", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "role:assign_users", "Assign users to roles", "Role", true });
            
            // Permission Management
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "permission:view", "View permissions", "Permission", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "permission:create", "Create new permissions", "Permission", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "permission:edit", "Edit permissions", "Permission", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "permission:delete", "Delete permissions", "Permission", true });
            
            // Application Management
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "app:view", "View applications", "Application", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "app:create", "Create new applications", "Application", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "app:edit", "Edit applications", "Application", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "app:delete", "Delete applications", "Application", true });
            
            // System Admin
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "system:admin", "System administrator access", "System", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "system:manage_settings", "Manage system settings", "System", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "system:view_logs", "View system logs", "System", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "system:audit", "View audit trail", "System", true });
            
            // Reporting
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "report:view", "View reports", "Report", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "report:create", "Create custom reports", "Report", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "report:export", "Export report data", "Report", true });
            
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "PermissionName", "Description", "Category", "IsActive" },
                values: new object[] { "report:schedule", "Schedule report generation", "Report", true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "user:view");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "user:create");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "user:edit");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "user:delete");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "user:view_roles");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "user:assign_roles");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "role:view");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "role:create");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "role:edit");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "role:delete");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "role:manage_permissions");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "role:assign_users");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "permission:view");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "permission:create");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "permission:edit");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "permission:delete");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "app:view");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "app:create");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "app:edit");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "app:delete");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "system:admin");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "system:manage_settings");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "system:view_logs");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "system:audit");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "report:view");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "report:create");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "report:export");
            
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "PermissionName",
                keyValue: "report:schedule");
        }
    }
}
