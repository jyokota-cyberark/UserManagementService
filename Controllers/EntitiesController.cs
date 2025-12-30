using System.Text.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;
using TransformationEngine.Integration.Services;
using TransformationEngine.Integration.Models;

namespace UserManagementService.Controllers;

/// <summary>
/// Generic entities API controller following the standardized contract.
/// Provides endpoints for the Discovery Service to fetch users
/// without knowing the specific implementation details.
/// Requires JWT authentication for all endpoints.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize] // Accept both Cookie and JWT authentication
public class EntitiesController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<EntitiesController> _logger;
    private readonly IIntegratedTransformationService? _transformationService;
    private readonly IPermissionService _permissionService;

    public EntitiesController(
        ApplicationDbContext context,
        ILogger<EntitiesController> logger,
        IPermissionService permissionService,
        IIntegratedTransformationService? transformationService = null)
    {
        _context = context;
        _logger = logger;
        _permissionService = permissionService;
        _transformationService = transformationService;
    }

    /// <summary>
    /// Get the current user's ID from JWT claims
    /// </summary>
    private int GetCurrentUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedAccessException("Invalid user token");
        }
        return userId;
    }

    /// <summary>
    /// Get list of available entity types.
    /// GET /api/entities/types
    /// </summary>
    /// <returns>List of entity type information</returns>
    [HttpGet("types")]
    public async Task<IActionResult> GetEntityTypes()
    {
        var userCount = await _context.Users.CountAsync();
        
        var entityTypes = new[]
        {
            new
            {
                typeKey = "user",
                typeName = "User",
                pluralName = "Users",
                description = "Users managed by the User Management Service",
                sourceService = "UserManagementService",
                totalCount = userCount,
                lastSyncedAt = (DateTime?)null,
                isActive = true
            }
        };

        return Ok(new
        {
            entityTypes,
            count = entityTypes.Length
        });
    }

    /// <summary>
    /// Get all entities of a specific type with pagination support.
    /// Entities are enriched with transformation rules before being returned.
    /// Requires user to have view permission on the entity type.
    /// </summary>
    /// <param name="entityType">Entity type (e.g., 'user')</param>
    /// <param name="page">Page number (1-based)</param>
    /// <param name="pageSize">Number of entities per page (10, 15, 25, 50, or 100)</param>
    /// <returns>Paginated list of entities as JSON (enriched with transformations)</returns>
    [HttpGet("{entityType}")]
    public async Task<IActionResult> GetAll(string entityType, [FromQuery] int page = 1, [FromQuery] int pageSize = 0)
    {
        if (entityType.ToLower() != "user")
        {
            return NotFound(new { error = "Entity type not found", entityType });
        }

        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasViewPermissionAsync(userId, entityType);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied access to {EntityType} entities", userId, entityType);
                return Forbid();
            }
            // Validate and normalize page size
            int validatedPageSize;
            try
            {
                validatedPageSize = Services.PaginationHelper.ValidatePageSize(pageSize);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { error = ex.Message });
            }

            var skip = Services.PaginationHelper.CalculateSkip(page, validatedPageSize);
            var users = await _context.Users
                .OrderBy(u => u.CreatedDate)
                .Skip(skip)
                .Take(validatedPageSize)
                .ToListAsync();

            var totalCount = await _context.Users.CountAsync();

            // Transform entities using the transformation sidecar
            var transformedEntities = await TransformEntitiesAsync(users);

            var response = new
            {
                EntityType = "User",
                TotalCount = totalCount,
                Page = page,
                PageSize = validatedPageSize,
                TotalPages = Services.PaginationHelper.CalculateTotalPages(totalCount, validatedPageSize),
                AllowedPageSizes = Services.PaginationHelper.AllowedPageSizes,
                Entities = transformedEntities
            };

            return Ok(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching entities");
            return StatusCode(500, new { error = "Error fetching entities", message = ex.Message });
        }
    }

    /// <summary>
    /// Get a specific entity by ID.
    /// Entity is enriched with transformation rules before being returned.
    /// Requires user to have view permission on the specific entity.
    /// </summary>
    /// <param name="entityType">Entity type (e.g., 'user')</param>
    /// <param name="id">Entity ID</param>
    /// <returns>Entity data as JSON (enriched with transformations)</returns>
    [HttpGet("{entityType}/{id}")]
    public async Task<IActionResult> GetById(string entityType, int id)
    {
        if (entityType.ToLower() != "user")
        {
            return NotFound(new { error = "Entity type not found", entityType });
        }

        try
        {
            // Check permission for specific entity
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasViewPermissionAsync(userId, entityType, id);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied access to {EntityType} entity {EntityId}", userId, entityType, id);
                return Forbid();
            }
            var user = await _context.Users.FindAsync(id);

            if (user == null)
            {
                return NotFound(new { error = "Entity not found", entityId = id });
            }

            // Transform entity using the transformation sidecar
            var transformedEntity = await TransformEntityAsync(user);
            return Ok(transformedEntity);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching entity {EntityId}", id);
            return StatusCode(500, new { error = "Error fetching entity", message = ex.Message });
        }
    }

    /// <summary>
    /// Get the total count of entities for a specific type.
    /// Requires user to have view permission on the entity type.
    /// </summary>
    /// <param name="entityType">Entity type (e.g., 'user')</param>
    /// <returns>Total entity count</returns>
    [HttpGet("{entityType}/count")]
    public async Task<IActionResult> GetCount(string entityType)
    {
        if (entityType.ToLower() != "user")
        {
            return NotFound(new { error = "Entity type not found", entityType });
        }

        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasViewPermissionAsync(userId, entityType);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied access to count {EntityType} entities", userId, entityType);
                return Forbid();
            }
            var count = await _context.Users.CountAsync();
            return Ok(new { entityType = "User", count });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting entity count");
            return StatusCode(500, new { error = "Error getting count", message = ex.Message });
        }
    }

    /// <summary>
    /// Get the entity type schema and metadata.
    /// </summary>
    /// <param name="entityType">Entity type (e.g., 'user')</param>
    /// <returns>Entity type metadata</returns>
    [HttpGet("{entityType}/schema")]
    public IActionResult GetSchema(string entityType)
    {
        if (entityType.ToLower() != "user")
        {
            return NotFound(new { error = "Entity type not found", entityType });
        }

        return Ok(new
        {
            EntityType = "User",
            SchemaVersion = "User-v1",
            Description = "User entities with profile information",
            Properties = new
            {
                Id = "int - Unique identifier",
                FirstName = "string - User's first name",
                LastName = "string - User's last name",
                Email = "string - User's email address",
                PhoneNumber = "string? - Contact phone number",
                Department = "string? - Department name",
                JobTitle = "string? - Job title",
                Address = "string? - Street address",
                City = "string? - City",
                Country = "string? - Country",
                DateOfBirth = "DateTime - Date of birth",
                CreatedDate = "DateTime - Creation timestamp",
                UpdatedDate = "DateTime - Last update timestamp",
                IsActive = "bool - Whether the user is active",
                Bio = "string? - User biography",
                EntityType = "string - Always 'User'"
            }
        });
    }

    /// <summary>
    /// Transform a single entity using the transformation sidecar.
    /// Returns the original entity if transformation is unavailable or fails.
    /// </summary>
    private async Task<object> TransformEntityAsync(User user)
    {
        if (_transformationService == null)
        {
            _logger.LogDebug("Transformation service not available, returning original entity");
            return user;
        }

        try
        {
            var rawDataJson = JsonSerializer.Serialize(user);
            var request = new TransformationRequest
            {
                EntityType = "User",
                EntityId = user.Id,
                RawData = rawDataJson
            };

            var result = await _transformationService.TransformAsync(request);

            if (result.Success && !string.IsNullOrEmpty(result.TransformedData))
            {
                // Deserialize the transformed data and merge with user object
                try
                {
                    var transformedDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result.TransformedData);
                    if (transformedDict != null)
                    {
                        // Create a merged object with transformed data
                        var mergedUser = JsonSerializer.Deserialize<User>(rawDataJson);
                        if (mergedUser != null)
                        {
                            // Apply transformed field values
                            foreach (var kvp in transformedDict)
                            {
                                var prop = typeof(User).GetProperty(kvp.Key);
                                if (prop != null && prop.CanWrite)
                                {
                                    try
                                    {
                                        var value = JsonSerializer.Deserialize(kvp.Value.GetRawText(), prop.PropertyType);
                                        prop.SetValue(mergedUser, value);
                                    }
                                    catch
                                    {
                                        // Skip properties that can't be deserialized
                                    }
                                }
                            }
                            return mergedUser;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to merge transformed data for user {UserId}, returning transformed JSON", user.Id);
                    // Return the transformed JSON directly if merging fails
                    return JsonSerializer.Deserialize<object>(result.TransformedData) ?? user;
                }
            }
            else
            {
                _logger.LogWarning("Transformation failed for user {UserId}: {Error}", user.Id, result.ErrorMessage);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error transforming user {UserId}", user.Id);
        }

        // Fallback to original entity if transformation fails
        return user;
    }

    /// <summary>
    /// Transform multiple entities in parallel using the transformation sidecar.
    /// Returns original entities if transformation is unavailable or fails for individual items.
    /// </summary>
    private async Task<List<object>> TransformEntitiesAsync(List<User> users)
    {
        if (_transformationService == null)
        {
            _logger.LogDebug("Transformation service not available, returning original entities");
            return users.Cast<object>().ToList();
        }

        // Transform entities in parallel for better performance
        var transformTasks = users.Select(async user =>
        {
            try
            {
                var rawDataJson = JsonSerializer.Serialize(user);
                var request = new TransformationRequest
                {
                    EntityType = "User",
                    EntityId = user.Id,
                    RawData = rawDataJson
                };

                var result = await _transformationService.TransformAsync(request);

                if (result.Success && !string.IsNullOrEmpty(result.TransformedData))
                {
                    // Deserialize the transformed data and merge with user object
                    try
                    {
                        var transformedDict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result.TransformedData);
                        if (transformedDict != null)
                        {
                            // Create a merged object with transformed data
                            var mergedUser = JsonSerializer.Deserialize<User>(rawDataJson);
                            if (mergedUser != null)
                            {
                                // Apply transformed field values
                                foreach (var kvp in transformedDict)
                                {
                                    var prop = typeof(User).GetProperty(kvp.Key);
                                    if (prop != null && prop.CanWrite)
                                    {
                                        try
                                        {
                                            var value = JsonSerializer.Deserialize(kvp.Value.GetRawText(), prop.PropertyType);
                                            prop.SetValue(mergedUser, value);
                                        }
                                        catch
                                        {
                                            // Skip properties that can't be deserialized
                                        }
                                    }
                                }
                                return (object)mergedUser;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to merge transformed data for user {UserId}, returning transformed JSON", user.Id);
                        // Return the transformed JSON directly if merging fails
                        return JsonSerializer.Deserialize<object>(result.TransformedData) ?? user;
                    }
                }
                else
                {
                    _logger.LogDebug("Transformation failed for user {UserId}: {Error}", user.Id, result.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error transforming user {UserId}", user.Id);
            }

            // Fallback to original entity if transformation fails
            return (object)user;
        });

        var transformedEntities = await Task.WhenAll(transformTasks);
        return transformedEntities.ToList();
    }
}
