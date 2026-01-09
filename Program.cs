using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;
using UserManagementService.Services.Serialization;
using UserManagementService.Logging;
using TransformationEngine.Integration.Extensions;
using TransformationEngine.Integration.Configuration;

// Enable timestamp without time zone for PostgreSQL compatibility
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// Configure file logging
builder.Services.Configure<FileLoggerOptions>(builder.Configuration.GetSection("LogFiles"));
builder.Services.AddSingleton<ILoggerProvider, FileLoggerProvider>();

// Add ApplicationDbContext with PostgreSQL
var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection")!;

// Replace environment variable placeholders
var postgresPassword = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD");

// Fallback: read from .env file if environment variable not set
if (string.IsNullOrEmpty(postgresPassword))
{
    // Try multiple possible paths for .env
    var possiblePaths = new[]
    {
        Path.Combine(AppContext.BaseDirectory, "../../../.env"),
        Path.Combine(AppContext.BaseDirectory, "../../.env"),
        Path.Combine(Directory.GetCurrentDirectory(), ".env"),
        "/Users/jason.yokota/Code/InventorySystem/.env"
    };

    foreach (var envPath in possiblePaths)
    {
        if (File.Exists(envPath))
        {
            Console.WriteLine($"📝 Loading .env from: {envPath}");
            var lines = File.ReadAllLines(envPath);
            var passwordLine = lines.FirstOrDefault(l => l.StartsWith("POSTGRES_PASSWORD="));
            if (passwordLine != null)
            {
                postgresPassword = passwordLine.Split('=')[1].Trim();
                Console.WriteLine($"✅ Found POSTGRES_PASSWORD");
                break;
            }
        }
    }
}

if (!string.IsNullOrEmpty(postgresPassword))
{
    Console.WriteLine($"🔐 Substituting password placeholder");
    Console.WriteLine($"   Password found: '{postgresPassword}'");
    
    // Set as environment variable so all services can access it
    Environment.SetEnvironmentVariable("POSTGRES_PASSWORD", postgresPassword);
    
    defaultConnection = defaultConnection.Replace("${POSTGRES_PASSWORD}", postgresPassword);
    Console.WriteLine($"✅ Connection string configured");
    Console.WriteLine($"   Final connection: {defaultConnection.Replace(postgresPassword, "***")}");
}
else
{
    Console.WriteLine($"⚠️ WARNING: POSTGRES_PASSWORD not found in environment or .env file");
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(defaultConnection, o => o.SetPostgresVersion(9, 6)));

Console.WriteLine("Using PostgreSQL database provider for User Management Service");

// Add Transformation Integration
builder.Services.AddTransformationIntegration(builder.Configuration, options =>
{
    options.ConnectionString = defaultConnection;
    options.MigrationsAssembly = "UserManagementService"; // Store migrations in this assembly
    options.EnableSidecar = true;
    options.EnableExternalApi = true;
    options.EnableQueueProcessor = true;
});
Console.WriteLine("Transformation Integration configured");

// Register Kafka Topic Manager (for centralized topic management)
builder.Services.AddSingleton<IKafkaTopicManager, KafkaTopicManager>();

// Register Kafka Producer Service (original - keep for backward compatibility)
builder.Services.AddSingleton<IKafkaProducerService, KafkaProducerService>();

// Register Configurable Kafka Producer Service (new)
builder.Services.AddSingleton<IConfigurableKafkaProducerService, ConfigurableKafkaProducerService>();

// Register Kafka Enrichment Service (background service for enriching raw topic messages)
builder.Services.AddHostedService<KafkaEnrichmentService>();
Console.WriteLine("Kafka Enrichment Service configured");

// Register Serialization Services (using centralized EntityContracts implementations)
builder.Services.AddSingleton<EntityContracts.Serialization.IAvroConverter, EntityContracts.Serialization.ReflectionAvroConverter>();
builder.Services.AddScoped<MessageSerializerFactory>(); // Scoped because it depends on ISchemaRegistryAdapter (scoped)

// Register Schema Registry Adapter (bridges ISchemaRegistryService to ISchemaRegistryAdapter)
builder.Services.AddScoped<EntityContracts.Serialization.ISchemaRegistryAdapter, UserManagementService.Services.SchemaRegistry.SchemaRegistryAdapter>();

// Register JSON serializer for DynamicEntityEvent
builder.Services.AddScoped<EntityContracts.Serialization.IMessageSerializer<DynamicEntityEvent>>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<EntityContracts.Serialization.JsonMessageSerializer<DynamicEntityEvent>>>();
    return new EntityContracts.Serialization.JsonMessageSerializer<DynamicEntityEvent>(logger);
});

// Register Configuration Service
builder.Services.AddScoped<IConfigService, ConfigService>();

// Register Sync History Service
builder.Services.AddScoped<ISyncHistoryService, SyncHistoryService>();

// Register Sync Notification Service (SignalR)
builder.Services.AddScoped<ISyncNotificationService, SyncNotificationService>();

// Register User Sync Service (handles all sync strategies)
builder.Services.AddScoped<IUserSyncService, UserSyncService>();

// Register User Service (with transformation support)
builder.Services.AddScoped<IUserService, UserService>();

// Register Authentication Services
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddScoped<IPasswordService, PasswordService>();
builder.Services.AddScoped<IMfaService, MfaService>();
builder.Services.AddScoped<IEmailService, EmailService>();

// Register Permission Service for RBAC/ABAC
builder.Services.AddScoped<IPermissionService, PermissionService>();

// Register Entity Schema Builder for dynamic schema discovery
builder.Services.AddScoped<IEntitySchemaBuilder, EntitySchemaBuilder>();

// Register Field Mapping Service
builder.Services.AddScoped<IFieldMappingService, FieldMappingService>();

// Register Dynamic Event Builder for flexible Kafka events
builder.Services.AddScoped<IDynamicEventBuilder, DynamicEventBuilder>();

// Register Policy Evaluation Service for sync/async policy calculation
builder.Services.AddScoped<IPolicyEvaluationService, PolicyEvaluationService>();

// Register Logout Service for centralized logout
builder.Services.AddScoped<ILogoutService, LogoutService>();

// Register Token Blacklist Service for JWT token revocation
builder.Services.AddScoped<UserManagementService.Services.Cache.ITokenBlacklistService, UserManagementService.Services.Cache.TokenBlacklistService>(sp =>
{
    var cache = sp.GetRequiredService<IDistributedCache>();
    var logger = sp.GetRequiredService<ILogger<UserManagementService.Services.Cache.TokenBlacklistService>>();
    var redis = sp.GetService<IConnectionMultiplexer>();
    return new UserManagementService.Services.Cache.TokenBlacklistService(cache, logger, redis);
});

// Register Token Validation Service for JWT blacklist checking
builder.Services.AddScoped<UserManagementService.Services.Authentication.TokenValidationService>();

// Register Outbox Service for transactional event publishing
builder.Services.AddScoped<IOutboxService, OutboxService>();

// Register Performance Testing Services
builder.Services.AddScoped<IPerformanceTestingService, PerformanceTestingService>();
builder.Services.AddScoped<IBottleneckAnalysisService, BottleneckAnalysisService>();

// Register Outbox Publisher Service (background service)
builder.Services.AddHostedService<OutboxPublisherService>();

// Register Schema Initialization Service (registers schemas at startup)
builder.Services.AddHostedService<UserManagementService.Services.SchemaRegistry.SchemaInitializationService>();

// Register HttpClientFactory for HTTP sync
builder.Services.AddHttpClient();

// Register Redis for user/role cache (with fallback to in-memory if unavailable)
var redisConnectionString = builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379";
IConnectionMultiplexer? redisConnection = null;
bool redisAvailable = false;

try
{
    redisConnection = ConnectionMultiplexer.Connect(redisConnectionString);
    if (redisConnection != null && redisConnection.IsConnected)
    {
        redisAvailable = true;
        builder.Services.AddSingleton(redisConnection);
        builder.Services.AddSingleton<UserManagementService.Services.Cache.IUserRoleCacheService, UserManagementService.Services.Cache.UserRoleCacheService>();
        builder.Services.AddHostedService<UserManagementService.Services.Cache.UserRoleCacheConsumer>();
        builder.Services.AddHostedService<UserManagementService.Services.Cache.CacheSeedService>();
        Console.WriteLine("Redis connection successful - cache services enabled");
    }
    else
    {
        Console.WriteLine("⚠️  Redis connection failed - falling back to in-memory cache");
        redisConnection?.Dispose();
    }
}
catch (Exception ex)
{
    Console.WriteLine($"⚠️  Failed to connect to Redis: {ex.Message} - falling back to in-memory cache");
}

if (!redisAvailable)
{
    // Register null IConnectionMultiplexer for services that optionally use Redis
    builder.Services.AddSingleton<IConnectionMultiplexer>(provider => null!);
    builder.Services.AddDistributedMemoryCache(); // Fallback to in-memory cache
    Console.WriteLine("Using in-memory distributed cache (Redis disabled or unavailable)");
}

// Add Session support for token storage
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
});

// Register Schema Registry Service
builder.Services.AddScoped<UserManagementService.Services.SchemaRegistry.ISchemaRegistryService, UserManagementService.Services.SchemaRegistry.SchemaRegistryService>();

// Register Schema Field Validation and Management Services
builder.Services.AddScoped<ISchemaFieldValidator, SchemaFieldValidator>();
builder.Services.AddScoped<ISchemaFieldManager, SchemaFieldManager>();

// Add SignalR for real-time notifications
builder.Services.AddSignalR();

Console.WriteLine($"User Management Service starting...");

// Add JWT Authentication
var jwtSecret = builder.Configuration["Jwt:Secret"] ?? throw new InvalidOperationException("JWT secret not configured");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "UserManagementService";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "InventorySystem";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignInScheme = Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme;
})
.AddCookie(options =>
{
    options.LoginPath = "/Login";
    options.LogoutPath = "/Logout";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
        ClockSkew = TimeSpan.Zero
    };
    
    // Add custom token validation to check blacklist
    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var tokenValidationService = context.HttpContext.RequestServices.GetRequiredService<UserManagementService.Services.Authentication.TokenValidationService>();
            await tokenValidationService.ValidateTokenAsync(context);
        }
    };
});

builder.Services.AddAuthorization();

// Add MVC and Razor Pages support
builder.Services.AddControllersWithViews()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    });
builder.Services.AddRazorPages(options =>
{
    // Require authentication for all pages by default
    options.Conventions.AuthorizeFolder("/");
    
    // Allow anonymous access to specific pages (must come after AuthorizeFolder)
    options.Conventions.AllowAnonymousToPage("/Login");
    options.Conventions.AllowAnonymousToPage("/ForgotPassword");
    options.Conventions.AllowAnonymousToPage("/ResetPassword");
});

// Add CORS policy
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Add Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "User Management Service API",
        Version = "v1",
        Description = "API for managing users with generic entity discovery endpoints"
    });
    
    // Custom schema ID to handle duplicate type names across namespaces
    options.CustomSchemaIds(type => 
    {
        var fullName = type.FullName;
        if (type.Name == "SchemaFieldInfo")
        {
            // Differentiate SchemaFieldInfo by namespace
            if (fullName?.Contains("Services.") == true)
                return "ServiceSchemaFieldInfo";
            if (fullName?.Contains("Controllers.") == true)
                return "ControllerSchemaFieldInfo";
            if (fullName?.Contains("Models.") == true)
                return "ModelSchemaFieldInfo";
        }
        return fullName ?? type.Name;
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "User Management Service API v1");
        c.RoutePrefix = "swagger";
    });
}
else
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseCors("AllowAll");

app.UseSession();

app.UseAuthentication();
app.UseAuthorization();

// Redirect root to dashboard home page (requires authentication)
app.MapGet("/", () => Results.Redirect("/Dashboard")).RequireAuthorization();

app.MapStaticAssets();

// Map MVC routes (default route)
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
   .WithStaticAssets();

// Map Razor Pages
app.MapRazorPages()
   .WithStaticAssets();

// Map SignalR Hubs
app.MapHub<UserManagementService.Hubs.SyncHub>("/SyncHub");
app.MapHub<UserManagementService.Hubs.PerformanceTestingHub>("/hubs/performance-testing");

// Initialize the database with seed data
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    
    // Initialize main user database
    var context = services.GetRequiredService<ApplicationDbContext>();
    var logger = services.GetRequiredService<ILogger<Program>>();
    var passwordService = services.GetRequiredService<IPasswordService>();

    DbInitializer.Initialize(context, passwordService);

    // Initialize configuration from appsettings.json if database is empty
    var configService = services.GetRequiredService<IConfigService>();
    await configService.InitializeFromAppSettingsAsync();
    Console.WriteLine("Configuration service initialized");

    // Initialize Kafka topics from centralized configuration
    var topicManager = services.GetRequiredService<IKafkaTopicManager>();
    await topicManager.InitializeTopicsAsync();
    Console.WriteLine("Kafka topics initialized");

    // Assign AllUsers role to all existing users
    await RoleSeeder.AssignAllUsersRoleAsync(context, logger);
    Console.WriteLine("AllUsers role assigned to existing users");

    // Set up break glass admin if not already configured
    var breakGlassConfig = await configService.GetBreakGlassAdminConfigAsync();
    if (!breakGlassConfig.UserId.HasValue)
    {
        // Get the system admin user
        var adminUser = await context.Users.FirstOrDefaultAsync(u => u.Email == "admin@system.local");
        if (adminUser != null)
        {
            // Assign Administrators role to admin user
            var adminRole = await context.Roles.FirstOrDefaultAsync(r => r.RoleName == SystemRoles.Administrators);
            if (adminRole != null && !context.UserRoles.Any(ur => ur.UserId == adminUser.Id && ur.RoleId == adminRole.Id))
            {
                context.UserRoles.Add(new UserRole
                {
                    UserId = adminUser.Id,
                    RoleId = adminRole.Id,
                    AssignedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }

            // Set as break glass admin
            await configService.SetValueAsync("BreakGlassAdmin:UserId", adminUser.Id.ToString());
            logger.LogWarning("Break glass admin automatically configured with user ID {UserId} (admin@system.local)", adminUser.Id);
            Console.WriteLine($"Break glass admin configured: admin@system.local (ID: {adminUser.Id})");
        }
    }
    // Migrate transformation database
    var transformationContext = services.GetRequiredService<TransformationEngine.Integration.Data.TransformationIntegrationDbContext>();
    try
    {
        await transformationContext.Database.MigrateAsync();
        Console.WriteLine("Transformation database migrated");
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Failed to migrate transformation database - tables may already exist");
    }
    
    // Seed transformation rules
    await TransformationRuleSeeder.SeedUserTransformationRulesAsync(transformationContext, logger);
    Console.WriteLine("Transformation rules seeded");
}

app.Run();

// Make the implicit Program class public so it can be used by tests
public partial class Program { }
