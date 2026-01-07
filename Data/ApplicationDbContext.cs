using Microsoft.EntityFrameworkCore;
using UserManagementService.Models;
using TransformationEngine.Integration.Configuration;
using TransformationEngine.Integration.Models;
using TransformationEngine.Integration.Data;

namespace UserManagementService.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users { get; set; }
    public DbSet<ConfigItem> Config { get; set; }
    public DbSet<SyncHistory> SyncHistory { get; set; }
    public DbSet<OutboxMessage> OutboxMessages { get; set; }

    // Authentication & Authorization tables
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<UserSecurityQuestion> UserSecurityQuestions { get; set; }
    public DbSet<Role> Roles { get; set; }
    public DbSet<UserRole> UserRoles { get; set; }
    public DbSet<RoleRole> RoleRoles { get; set; }
    public DbSet<Permission> Permissions { get; set; }
    public DbSet<RolePermission> RolePermissions { get; set; }
    public DbSet<PasswordResetToken> PasswordResetTokens { get; set; }

    // Performance Testing tables
    public DbSet<PerformanceTestRun> PerformanceTestRuns { get; set; }
    public DbSet<PerformanceMetrics> PerformanceMetrics { get; set; }
    public DbSet<SeedDataset> SeedDatasets { get; set; }

    // Transformation tables
    public DbSet<TransformationConfigEntity> TransformationConfigs { get; set; }
    public DbSet<TransformationRule> TransformationRules { get; set; }
    public DbSet<TransformationJobQueue> TransformationJobQueue { get; set; }
    public DbSet<TransformationHistory> TransformationHistory { get; set; }

    // Field Mapping tables
    public DbSet<FieldMapping> FieldMappings { get; set; }
    
    // Schema Change Audit tables
    public DbSet<SchemaChangeLog> SchemaChangeLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Email).IsUnique();

            // Ignore the explicit interface implementation properties
            entity.Ignore("IEntity.Id");
            entity.Ignore("IEntity.CreatedAt");
            entity.Ignore("IEntity.UpdatedAt");
            entity.Ignore("IEntity.EntityType");
        });

        // Configure authentication & authorization tables
        ConfigureAuthenticationTables(modelBuilder);

        // Configure transformation tables (using configuration from TransformationIntegrationDbContext)
        ConfigureTransformationTables(modelBuilder);

        // Configure field mapping tables
        ConfigureFieldMappingTables(modelBuilder);

        // Configure outbox messages
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.HasIndex(e => new { e.Status, e.CreatedAt });
        });
    }

    private void ConfigureAuthenticationTables(ModelBuilder modelBuilder)
    {
        // RefreshTokens
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => new { e.UserId, e.ExpiresAt });
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // UserSecurityQuestions
        modelBuilder.Entity<UserSecurityQuestion>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.UserId, e.QuestionType }).IsUnique();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.User)
                .WithMany(u => u.SecurityQuestions)
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Roles
        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.RoleName).IsUnique();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            // Seed system roles
            entity.HasData(
                new Role
                {
                    Id = 1,
                    RoleName = SystemRoles.Administrators,
                    DisplayName = "Administrators",
                    Description = "Full system access to all applications",
                    IsSystemRole = true,
                    IsActive = true,
                    CreatedAt = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new Role
                {
                    Id = 2,
                    RoleName = SystemRoles.AllUsers,
                    DisplayName = "All Users",
                    Description = "Default role for all users",
                    IsSystemRole = true,
                    IsActive = true,
                    CreatedAt = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            );
        });

        // UserRoles
        modelBuilder.Entity<UserRole>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.UserId, e.RoleId }).IsUnique();
            entity.Property(e => e.AssignedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.User)
                .WithMany(u => u.UserRoles)
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Role)
                .WithMany(r => r.UserRoles)
                .HasForeignKey(e => e.RoleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // PasswordResetTokens
        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => new { e.UserId, e.ExpiresAt });
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Permissions
        modelBuilder.Entity<Permission>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.PermissionName).IsUnique();
            entity.HasIndex(e => e.Category);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
        });

        // RolePermissions
        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.RoleId, e.PermissionId }).IsUnique();
            entity.Property(e => e.AssignedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.Role)
                .WithMany(r => r.RolePermissions)
                .HasForeignKey(e => e.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Permission)
                .WithMany(p => p.RolePermissions)
                .HasForeignKey(e => e.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // RoleRoles (role-to-role relationships)
        modelBuilder.Entity<RoleRole>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.ParentRoleId, e.ChildRoleId }).IsUnique();
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.ParentRole)
                .WithMany(r => r.ChildRoles)
                .HasForeignKey(e => e.ParentRoleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.ChildRole)
                .WithMany(r => r.ParentRoles)
                .HasForeignKey(e => e.ChildRoleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure performance testing tables
        ConfigurePerformanceTestingTables(modelBuilder);
    }

    private void ConfigurePerformanceTestingTables(ModelBuilder modelBuilder)
    {
        // PerformanceTestRuns
        modelBuilder.Entity<PerformanceTestRun>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TestRunId).IsUnique();
            entity.HasIndex(e => new { e.Scenario, e.CreatedAt });
            entity.HasIndex(e => e.CorrelationId);
            entity.Property(e => e.TestRunId).IsRequired().HasMaxLength(50);
            entity.Property(e => e.CorrelationId).IsRequired().HasMaxLength(50);
            entity.Property(e => e.Scenario).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.SeedDataset)
                .WithMany(s => s.TestRuns)
                .HasForeignKey(e => e.SeedDatasetId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // PerformanceMetrics
        modelBuilder.Entity<PerformanceMetrics>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TestRunId);
            entity.Property(e => e.JobId).HasMaxLength(100);
            entity.Property(e => e.TestMode).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.TestRun)
                .WithMany(t => t.Metrics)
                .HasForeignKey(e => e.TestRunId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // SeedDatasets
        modelBuilder.Entity<SeedDataset>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.DatasetName);
            entity.HasIndex(e => new { e.Scenario, e.CreatedAt });
            entity.Property(e => e.DatasetName).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Scenario).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
        });
    }

    private void ConfigureTransformationTables(ModelBuilder modelBuilder)
    {
        // TransformationConfig
        modelBuilder.Entity<TransformationConfigEntity>(entity =>
        {
            entity.ToTable("TransformationConfig");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.EntityType).IsUnique();
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.Mode).IsRequired().HasMaxLength(20);
            entity.Property(e => e.RuleStorage).IsRequired().HasMaxLength(20);
            entity.Property(e => e.ExternalApiUrl).HasMaxLength(500);
            entity.Property(e => e.KafkaEnrichmentConfig).HasColumnType("jsonb");
            entity.Property(e => e.CustomSettings).HasColumnType("jsonb");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("NOW()");
        });

        // TransformationRules
        modelBuilder.Entity<TransformationRule>(entity =>
        {
            entity.ToTable("TransformationRules");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.EntityType, e.RuleName });
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.RuleName).IsRequired().HasMaxLength(100);
            entity.Property(e => e.RuleType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.Configuration).HasColumnType("jsonb");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("NOW()");
        });

        // TransformationJobQueue
        modelBuilder.Entity<TransformationJobQueue>(entity =>
        {
            entity.ToTable("TransformationJobQueue");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.EntityType, e.Status });
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.RawData).HasColumnType("jsonb");
            entity.Property(e => e.GeneratedFields).HasColumnType("jsonb");
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
        });

        // TransformationHistory
        modelBuilder.Entity<TransformationHistory>(entity =>
        {
            entity.ToTable("TransformationHistory");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.EntityType, e.EntityId, e.CreatedAt });
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.Mode).IsRequired().HasMaxLength(20);
            entity.Property(e => e.RulesApplied).HasColumnType("jsonb");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");
        });
    }

    private void ConfigureFieldMappingTables(ModelBuilder modelBuilder)
    {
        // FieldMappings
        modelBuilder.Entity<FieldMapping>(entity =>
        {
            entity.ToTable("FieldMappings");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.EntityType, e.TargetFieldName }).IsUnique();
            entity.HasIndex(e => e.EntityType);
            entity.HasIndex(e => e.MappingType);
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(50);
            entity.Property(e => e.SourceFieldName).HasMaxLength(100);
            entity.Property(e => e.TargetFieldName).IsRequired().HasMaxLength(100);
            entity.Property(e => e.MappingType).IsRequired().HasMaxLength(20);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            entity.HasOne(e => e.TransformationRule)
                .WithMany()
                .HasForeignKey(e => e.TransformationRuleId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}
