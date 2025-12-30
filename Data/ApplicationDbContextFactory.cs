using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace UserManagementService.Data;

/// <summary>
/// Factory for creating ApplicationDbContext at design time (for migrations)
/// </summary>
public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();

        // Get connection string from environment variable or use default
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=inventorypoc_users;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(connectionString, o => o.SetPostgresVersion(9, 6));

        return new ApplicationDbContext(optionsBuilder.Options);
    }
}
