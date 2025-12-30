using Microsoft.EntityFrameworkCore;
using UserManagementService.Models;

namespace UserManagementService.Data;

public static class RoleSeeder
{
    public static async Task AssignAllUsersRoleAsync(ApplicationDbContext context, ILogger logger)
    {
        try
        {
            // Get AllUsers role
            var allUsersRole = await context.Roles
                .FirstOrDefaultAsync(r => r.RoleName == SystemRoles.AllUsers);

            if (allUsersRole == null)
            {
                logger.LogWarning("AllUsers role not found");
                return;
            }

            // Get all active users who don't have AllUsers role
            var usersWithoutAllUsersRole = await context.Users
                .Where(u => u.IsActive)
                .Where(u => !context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == allUsersRole.Id))
                .ToListAsync();

            if (!usersWithoutAllUsersRole.Any())
            {
                logger.LogInformation("All users already have AllUsers role");
                return;
            }

            // Assign AllUsers role to all users
            foreach (var user in usersWithoutAllUsersRole)
            {
                context.UserRoles.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = allUsersRole.Id,
                    AssignedAt = DateTime.UtcNow
                });
            }

            await context.SaveChangesAsync();

            logger.LogInformation("Assigned AllUsers role to {Count} users", usersWithoutAllUsersRole.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error assigning AllUsers role to existing users");
            throw;
        }
    }
}
