using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;
using EntityContracts;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/roles")]
[Authorize] // Accept both Cookie and JWT authentication
public class RolesController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<RolesController> _logger;
    private readonly IPermissionService _permissionService;
    private readonly IConfigService _configService;
    private readonly IConfigurableKafkaProducerService _kafkaProducer;
    private readonly IOutboxService _outboxService;
    private readonly IConfiguration _configuration;

    public RolesController(
        ApplicationDbContext context,
        ILogger<RolesController> logger,
        IPermissionService permissionService,
        IConfigService configService,
        IConfigurableKafkaProducerService kafkaProducer,
        IOutboxService outboxService,
        IConfiguration configuration)
    {
        _context = context;
        _logger = logger;
        _permissionService = permissionService;
        _configService = configService;
        _kafkaProducer = kafkaProducer;
        _outboxService = outboxService;
        _configuration = configuration;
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
    /// Check if a role is the system administrator role
    /// </summary>
    private bool IsSystemAdministratorRole(Role role)
    {
        return role.RoleName == SystemRoles.Administrators;
    }

    /// <summary>
    /// Check if a role is a protected system role (System Administrator or AllUsers)
    /// </summary>
    private bool IsProtectedSystemRole(Role role)
    {
        return role.RoleName == SystemRoles.Administrators || role.RoleName == SystemRoles.AllUsers;
    }

    [HttpGet]
    public async Task<IActionResult> GetRoles()
    {
        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasViewPermissionAsync(userId, "role");

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied access to view roles", userId);
                return Forbid();
            }

            var roles = await _context.Roles
                .Where(r => r.IsActive)
                .Select(r => new
                {
                    r.Id,
                    r.RoleName,
                    r.DisplayName,
                    r.Description,
                    r.IsSystemRole,
                    r.IsActive,
                    r.CreatedAt,
                    isReadOnly = r.RoleName == SystemRoles.Administrators || r.RoleName == SystemRoles.AllUsers,
                    MemberCount = r.UserRoles.Count
                })
                .ToListAsync();

            return Ok(roles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching roles");
            return StatusCode(500, new { error = "An error occurred while fetching roles" });
        }
    }

    [HttpGet("search")]
    [AllowAnonymous]
    public async Task<IActionResult> SearchRoles([FromQuery] string? search = "", [FromQuery] int limit = 10)
    {
        try
        {
            if (limit > 50) limit = 50; // Cap at 50 to prevent abuse

            var query = _context.Roles.Where(r => r.IsActive).AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var searchLower = search.ToLower();
                query = query.Where(r =>
                    r.RoleName.ToLower().Contains(searchLower) ||
                    r.DisplayName.ToLower().Contains(searchLower) ||
                    (r.Description != null && r.Description.ToLower().Contains(searchLower)));
            }

            var roles = await query
                .OrderBy(r => r.DisplayName ?? r.RoleName)
                .Take(limit)
                .Select(r => new
                {
                    r.Id,
                    name = r.DisplayName ?? r.RoleName,
                    description = r.Description ?? string.Empty,
                    r.RoleName
                })
                .ToListAsync();

            _logger.LogInformation("Searched roles with term '{Search}' and got {Count} results", search, roles.Count);
            return Ok(roles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching roles");
            return StatusCode(500, new { error = "An error occurred while searching roles" });
        }
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetRole(int id)
    {
        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasViewPermissionAsync(userId, "role", id);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied access to view role {RoleId}", userId, id);
                return Forbid();
            }

            _logger.LogDebug("Loading role {RoleId} for user {UserId}", id, userId);

            // Load the role with all related data
            var role = await _context.Roles
                .Include(r => r.UserRoles)
                .ThenInclude(ur => ur.User)
                .Include(r => r.ChildRoles)
                .ThenInclude(rr => rr.ChildRole)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (role == null)
            {
                _logger.LogWarning("Role {RoleId} not found", id);
                return NotFound(new { error = "Role not found" });
            }

            _logger.LogDebug("Role {RoleId} loaded. UserRoles count: {UserRolesCount}, ChildRoles count: {ChildRolesCount}", 
                id, role.UserRoles?.Count ?? 0, role.ChildRoles?.Count ?? 0);

            // Get system admin user ID
            var breakGlassConfig = await _configService.GetBreakGlassAdminConfigAsync();
            var systemAdminUserId = breakGlassConfig?.UserId ?? 0;

            // Build members list (both users and linked roles)
            var allMembers = new List<object>();

            try
            {
                // Add user members - reload separately to ensure data is populated
                var userRoles = (role.UserRoles ?? new List<UserRole>()).ToList();
                foreach (var userRole in userRoles)
                {
                    if (userRole?.User != null)
                    {
                        allMembers.Add(new
                        {
                            userRole.User.Id,
                            userRole.User.Email,
                            Name = userRole.User.FullName ?? string.Empty,
                            userRole.AssignedAt,
                            IsSystemAdmin = userRole.User.Id == systemAdminUserId,
                            memberType = "User"
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing user roles for role {RoleId}", id);
                throw;
            }

            try
            {
                // Add linked roles - reload separately to ensure data is populated
                var childRoles = (role.ChildRoles ?? new List<RoleRole>()).ToList();
                foreach (var roleRole in childRoles)
                {
                    if (roleRole?.ChildRole != null)
                    {
                        allMembers.Add(new
                        {
                            roleRole.ChildRole.Id,
                            roleRole.ChildRole.RoleName,
                            Name = roleRole.ChildRole.DisplayName ?? roleRole.ChildRole.RoleName ?? string.Empty,
                            roleRole.CreatedAt,
                            memberType = "Role"
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing child roles for role {RoleId}", id);
                throw;
            }

            var result = new
            {
                role.Id,
                role.RoleName,
                role.DisplayName,
                role.Description,
                role.IsSystemRole,
                role.IsActive,
                role.CreatedAt,
                role.UpdatedAt,
                isReadOnly = role.RoleName == SystemRoles.Administrators,
                MemberCount = role.UserRoles?.Count ?? 0,
                LinkedRoleCount = role.ChildRoles?.Count ?? 0,
                members = allMembers
            };

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching role {RoleId}", id);
            return StatusCode(500, new { error = "An error occurred while fetching role", details = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(userId, "role", "write");

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to create role", userId);
                return Forbid();
            }
            // Check if role name already exists
            if (await _context.Roles.AnyAsync(r => r.RoleName == request.RoleName))
            {
                return BadRequest(new { error = "Role name already exists" });
            }

            var role = new Role
            {
                RoleName = request.RoleName,
                DisplayName = request.DisplayName,
                Description = request.Description,
                IsSystemRole = false,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            _context.Roles.Add(role);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Role {RoleName} created", role.RoleName);

            // Publish role change event to Kafka
            await _kafkaProducer.PublishRoleChangeEventAsync(RoleChangeEvent.FromRole(role, "Created"));

            return CreatedAtAction(nameof(GetRole), new { id = role.Id }, new
            {
                role.Id,
                role.RoleName,
                role.DisplayName,
                role.Description
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating role");
            return StatusCode(500, new { error = "An error occurred while creating role" });
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateRole(int id, [FromBody] UpdateRoleRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new { error = "Invalid request data" });
        }

        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(userId, "role", "update", id);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to update role {RoleId}", userId, id);
                return Forbid();
            }
            var role = await _context.Roles.FindAsync(id);

            if (role == null)
            {
                return NotFound(new { error = "Role not found" });
            }

            // Prevent modification of system administrator role
            if (IsSystemAdministratorRole(role))
            {
                return BadRequest(new { error = "System Administrator role is read-only and cannot be modified" });
            }

            // Prevent modification of AllUsers role
            if (role.RoleName == SystemRoles.AllUsers)
            {
                return BadRequest(new { error = "AllUsers role is built-in and read-only. Cannot modify" });
            }

            if (role.IsSystemRole)
            {
                return BadRequest(new { error = "Cannot modify system roles" });
            }

            role.DisplayName = request.DisplayName;
            role.Description = request.Description;
            role.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            _logger.LogInformation("Role {RoleName} updated", role.RoleName);

            // Publish role change event to Kafka
            await _kafkaProducer.PublishRoleChangeEventAsync(RoleChangeEvent.FromRole(role, "Updated"));

            return Ok(new
            {
                role.Id,
                role.RoleName,
                role.DisplayName,
                role.Description
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating role {RoleId}", id);
            return StatusCode(500, new { error = "An error occurred while updating role" });
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteRole(int id)
    {
        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(userId, "role", "delete", id);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to delete role {RoleId}", userId, id);
                return Forbid();
            }
            var role = await _context.Roles
                .Include(r => r.UserRoles)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (role == null)
            {
                return NotFound(new { error = "Role not found" });
            }

            // Prevent deletion of system administrator role
            if (IsSystemAdministratorRole(role))
            {
                return BadRequest(new { error = "System Administrator role is read-only and cannot be deleted" });
            }

            // Prevent deletion of AllUsers role
            if (role.RoleName == SystemRoles.AllUsers)
            {
                return BadRequest(new { error = "AllUsers role is built-in and read-only. Cannot delete" });
            }

            if (role.IsSystemRole)
            {
                return BadRequest(new { error = "Cannot delete system roles" });
            }

            if (role.UserRoles.Any())
            {
                return BadRequest(new { error = $"Cannot delete role with {role.UserRoles.Count} members. Remove all members first." });
            }

            _context.Roles.Remove(role);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Role {RoleName} deleted", role.RoleName);

            // Publish role change event to Kafka
            await _kafkaProducer.PublishRoleChangeEventAsync(RoleChangeEvent.FromRole(role, "Deleted"));

            return Ok(new { message = $"Role '{role.RoleName}' deleted successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting role {RoleId}", id);
            return StatusCode(500, new { error = "An error occurred while deleting role" });
        }
    }

    [HttpPost("{roleId}/users/{userId}")]
    public async Task<IActionResult> AssignUserToRole(int roleId, int userId)
    {
        try
        {
            // Check permission
            var currentUserId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(currentUserId, "role", "write", roleId);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to assign users to role {RoleId}", currentUserId, roleId);
                return Forbid();
            }
            var role = await _context.Roles.FindAsync(roleId);
            if (role == null)
            {
                return NotFound(new { error = "Role not found" });
            }

            // Prevent manual assignment to AllUsers role (automatic assignment only)
            if (role.RoleName == SystemRoles.AllUsers)
            {
                return BadRequest(new { error = "Cannot manually assign users to AllUsers role. Users are automatically assigned upon creation." });
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                return NotFound(new { error = "User not found" });
            }

            // Check if already assigned
            if (await _context.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.RoleId == roleId))
            {
                return BadRequest(new { error = "User is already assigned to this role" });
            }

            var userRole = new UserRole
            {
                UserId = userId,
                RoleId = roleId,
                AssignedAt = DateTime.UtcNow
            };

            _context.UserRoles.Add(userRole);
            
            // Create event
            var memberEvent = RoleMemberChangeEvent.Create(
                roleId, Guid.Parse($"00000000-0000-0000-0000-{userId:D12}"), role.RoleName, user.Username, "Added", User.Identity?.Name);
            
            // Save to outbox (transactional with DB)
            await _outboxService.AddMessageAsync(
                _configuration["Kafka:RoleMemberTopic"] ?? "role-member-changes",
                "RoleMemberChange",
                memberEvent);
            
            await _context.SaveChangesAsync();

            _logger.LogInformation("User {UserId} assigned to role {RoleName}", userId, role.RoleName);
            
            // Fallback: Immediate publish attempt
            try
            {
                await _kafkaProducer.PublishRoleMemberChangeEventAsync(memberEvent);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Immediate Kafka publish failed, will retry via outbox");
            }
            
            // Trigger recalculation for this user's permissions
            await TriggerUserPermissionRecalculation(userId);

            return Ok(new { message = $"User assigned to role '{role.RoleName}' successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error assigning user {UserId} to role {RoleId}", userId, roleId);
            return StatusCode(500, new { error = "An error occurred while assigning user to role" });
        }
    }

    [HttpDelete("{roleId}/users/{userId}")]
    public async Task<IActionResult> RemoveUserFromRole(int roleId, int userId)
    {
        try
        {
            // Check permission
            var currentUserId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(currentUserId, "role", "delete", roleId);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to remove users from role {RoleId}", currentUserId, roleId);
                return Forbid();
            }
            var userRole = await _context.UserRoles
                .FirstOrDefaultAsync(ur => ur.UserId == userId && ur.RoleId == roleId);

            if (userRole == null)
            {
                return NotFound(new { error = "User role assignment not found" });
            }

            var role = await _context.Roles.FindAsync(roleId);
            if (role == null)
            {
                return NotFound(new { error = "Role not found" });
            }

            // Prevent removing break glass admin from system administrator role
            if (IsSystemAdministratorRole(role))
            {
                var breakGlassConfig = await _configService.GetBreakGlassAdminConfigAsync();
                if (breakGlassConfig.UserId == userId)
                {
                    return BadRequest(new { error = "Cannot remove the break glass admin from the System Administrator role" });
                }
            }

            // Prevent removing users from AllUsers system role
            if (role?.RoleName == SystemRoles.AllUsers)
            {
                return BadRequest(new { error = "Cannot remove users from AllUsers role" });
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                return NotFound(new { error = "User not found" });
            }

            _context.UserRoles.Remove(userRole);
            
            // Create event
            var memberEvent = RoleMemberChangeEvent.Create(
                roleId, Guid.Parse($"00000000-0000-0000-0000-{userId:D12}"), role!.RoleName, user.Username, "Removed", User.Identity?.Name ?? "Unknown");
            
            // Save to outbox
            await _outboxService.AddMessageAsync(
                _configuration["Kafka:RoleMemberTopic"] ?? "role-member-changes",
                "RoleMemberChange",
                memberEvent);
            
            await _context.SaveChangesAsync();

            _logger.LogInformation("User {UserId} removed from role {RoleId}", userId, roleId);
            
            // Fallback: Immediate publish attempt
            try
            {
                await _kafkaProducer.PublishRoleMemberChangeEventAsync(memberEvent);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Immediate Kafka publish failed, will retry via outbox");
            }
            
            // Trigger recalculation for this user's permissions
            await TriggerUserPermissionRecalculation(userId);

            return Ok(new { message = "User removed from role successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing user {UserId} from role {RoleId}", userId, roleId);
            return StatusCode(500, new { error = "An error occurred while removing user from role" });
        }
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetUserRoles(int userId)
    {
        try
        {
            var roles = await _context.UserRoles
                .Where(ur => ur.UserId == userId)
                .Select(ur => new
                {
                    ur.Role.Id,
                    ur.Role.RoleName,
                    ur.Role.DisplayName,
                    ur.Role.Description,
                    ur.Role.IsSystemRole,
                    ur.AssignedAt
                })
                .ToListAsync();

            return Ok(roles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching roles for user {UserId}", userId);
            return StatusCode(500, new { error = "An error occurred while fetching user roles" });
        }
    }

    // Role-to-Role Assignment Endpoints
    [HttpPost("{roleId}/roles/{linkedRoleId}")]
    public async Task<IActionResult> AddRoleToRole(int roleId, int linkedRoleId)
    {
        try
        {
            // Check permission
            var currentUserId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(currentUserId, "role", "write", roleId);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to add roles to role {RoleId}", currentUserId, roleId);
                return Forbid();
            }

            var parentRole = await _context.Roles.FindAsync(roleId);
            var childRole = await _context.Roles.FindAsync(linkedRoleId);

            if (parentRole == null || childRole == null)
            {
                return NotFound(new { error = "One or both roles not found" });
            }

            // Prevent adding a role to itself
            if (roleId == linkedRoleId)
            {
                return BadRequest(new { error = "A role cannot be added to itself" });
            }

            // Check if this assignment already exists
            var existingAssignment = await _context.RoleRoles
                .FirstOrDefaultAsync(rr => rr.ParentRoleId == roleId && rr.ChildRoleId == linkedRoleId);

            if (existingAssignment != null)
            {
                return BadRequest(new { error = "This role is already linked to the parent role" });
            }

            var roleRole = new RoleRole
            {
                ParentRoleId = roleId,
                ChildRoleId = linkedRoleId,
                CreatedAt = DateTime.UtcNow
            };

            _context.RoleRoles.Add(roleRole);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Role {LinkedRoleId} added to role {RoleId}", linkedRoleId, roleId);

            return Ok(new { message = "Role added successfully", id = linkedRoleId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding role {LinkedRoleId} to role {RoleId}", linkedRoleId, roleId);
            return StatusCode(500, new { error = "An error occurred while adding role" });
        }
    }

    [HttpDelete("{roleId}/roles/{linkedRoleId}")]
    public async Task<IActionResult> RemoveRoleFromRole(int roleId, int linkedRoleId)
    {
        try
        {
            // Check permission
            var currentUserId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(currentUserId, "role", "delete", roleId);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to remove roles from role {RoleId}", currentUserId, roleId);
                return Forbid();
            }

            var roleRole = await _context.RoleRoles
                .FirstOrDefaultAsync(rr => rr.ParentRoleId == roleId && rr.ChildRoleId == linkedRoleId);

            if (roleRole == null)
            {
                return NotFound(new { error = "Role assignment not found" });
            }

            _context.RoleRoles.Remove(roleRole);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Role {LinkedRoleId} removed from role {RoleId}", linkedRoleId, roleId);

            return Ok(new { message = "Role removed successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing role {LinkedRoleId} from role {RoleId}", linkedRoleId, roleId);
            return StatusCode(500, new { error = "An error occurred while removing role" });
        }
    }

    [HttpGet("{roleId}/roles")]
    public async Task<IActionResult> GetLinkedRoles(int roleId)
    {
        try
        {
            var linkedRoles = await _context.RoleRoles
                .Where(rr => rr.ParentRoleId == roleId && rr.ChildRole != null)
                .Select(rr => new
                {
                    rr.ChildRole!.Id,
                    rr.ChildRole!.RoleName,
                    rr.ChildRole!.DisplayName,
                    rr.ChildRole!.Description,
                    rr.ChildRole!.IsSystemRole,
                    rr.CreatedAt
                })
                .ToListAsync();

            return Ok(linkedRoles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching linked roles for role {RoleId}", roleId);
            return StatusCode(500, new { error = "An error occurred while fetching linked roles" });
        }
    }

    [HttpGet("{roleId}/permissions")]
    public async Task<IActionResult> GetRolePermissions(int roleId)
    {
        try
        {
            var permissions = await _context.RolePermissions
                .Where(rp => rp.RoleId == roleId)
                .Include(rp => rp.Permission)
                .Select(rp => new
                {
                    rp.Permission.Id,
                    PermissionId = rp.Permission.Id,
                    rp.Permission.PermissionName,
                    rp.Permission.Description,
                    rp.Permission.Category,
                    rp.AssignedAt
                })
                .ToListAsync();

            return Ok(permissions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching permissions for role {RoleId}", roleId);
            return StatusCode(500, new { error = "An error occurred while fetching role permissions" });
        }
    }

    [HttpPut("{roleId}/permissions")]
    public async Task<IActionResult> UpdateRolePermissions(int roleId, [FromBody] UpdateRolePermissionsRequest request)
    {
        try
        {
            // Check permission
            var userId = GetCurrentUserId();
            var hasPermission = await _permissionService.HasPermissionAsync(userId, "role", "update", roleId);

            if (!hasPermission)
            {
                _logger.LogWarning("User {UserId} denied permission to update role permissions {RoleId}", userId, roleId);
                return Forbid();
            }

            var role = await _context.Roles.FindAsync(roleId);
            if (role == null)
            {
                return NotFound(new { error = "Role not found" });
            }

            // Prevent modification of system administrator role
            if (IsSystemAdministratorRole(role))
            {
                return BadRequest(new { error = "System Administrator role has all permissions enabled and is read-only. Cannot modify permissions" });
            }

            // Prevent modification of AllUsers role
            if (role.RoleName == SystemRoles.AllUsers)
            {
                return BadRequest(new { error = "AllUsers role is built-in and read-only. Cannot modify permissions" });
            }

            // Remove existing permissions
            var existingPermissions = await _context.RolePermissions
                .Where(rp => rp.RoleId == roleId)
                .ToListAsync();
            _context.RolePermissions.RemoveRange(existingPermissions);

            // Add new permissions
            if (request.PermissionIds != null && request.PermissionIds.Any())
            {
                foreach (var permissionId in request.PermissionIds)
                {
                    var rolePermission = new RolePermission
                    {
                        RoleId = roleId,
                        PermissionId = permissionId,
                        AssignedAt = DateTime.UtcNow
                    };
                    _context.RolePermissions.Add(rolePermission);
                }
            }

            role.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            _logger.LogInformation("Permissions updated for role {RoleId}", roleId);
            
            // Trigger role recalculation
            await TriggerRoleRecalculation(roleId);

            return Ok(new { message = "Role permissions updated successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating role permissions {RoleId}", roleId);
            return StatusCode(500, new { error = "An error occurred while updating role permissions" });
        }
    }

    /// <summary>
    /// Trigger recalculation of effective permissions for all users with this role
    /// </summary>
    private async Task TriggerRoleRecalculation(int roleId)
    {
        try
        {
            // Call EffectivePolicyService to recalculate permissions
            using var httpClient = new HttpClient();
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            
            var request = new HttpRequestMessage(HttpMethod.Post, 
                $"http://localhost:5006/api/effective-permissions/roles/{roleId}/recalculate");
            
            var response = await httpClient.SendAsync(request);
            
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation("Successfully triggered role recalculation for role {RoleId}", roleId);
            }
            else
            {
                _logger.LogWarning("Failed to trigger role recalculation for role {RoleId}: {StatusCode}", roleId, response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering role recalculation for role {RoleId}", roleId);
        }
    }

    private async Task TriggerUserPermissionRecalculation(int userId)
    {
        try
        {
            // Call EffectivePolicyService to recalculate permissions for a specific user
            using var httpClient = new HttpClient();
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            
            var request = new HttpRequestMessage(HttpMethod.Post, 
                $"http://localhost:5006/api/effective-permissions/users/{userId}/recalculate");
            
            var response = await httpClient.SendAsync(request);
            
            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation("Successfully triggered permission recalculation for user {UserId}", userId);
            }
            else
            {
                _logger.LogWarning("Failed to trigger permission recalculation for user {UserId}: {StatusCode}", userId, response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering permission recalculation for user {UserId}", userId);
        }
    }

    // GET: api/roles/display-info
    [HttpGet("display-info")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAllRoleDisplayInfo()
    {
        try
        {
            var roles = await _context.Roles
                .Where(r => r.IsActive)
                .Select(r => new RoleDisplayInfoDto
                {
                    RoleId = r.Id,
                    RoleName = r.RoleName,
                    DisplayName = r.DisplayName,
                    IsActive = r.IsActive,
                    UpdatedAt = r.UpdatedAt ?? r.CreatedAt
                })
                .ToListAsync();

            _logger.LogInformation("Retrieved display info for {Count} active roles", roles.Count);
            return Ok(roles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving role display info");
            return StatusCode(500, new { error = "An error occurred while retrieving role display info" });
        }
    }
}

public class CreateRoleRequest
{
    public string RoleName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class UpdateRoleRequest
{
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class UpdateRolePermissionsRequest
{
    public List<int> PermissionIds { get; set; } = new();
}

