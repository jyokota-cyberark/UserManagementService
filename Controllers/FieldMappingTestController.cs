using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

public class FieldMappingTestController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IFieldMappingService _fieldMappingService;
    private readonly ILogger<FieldMappingTestController> _logger;

    public FieldMappingTestController(
        ApplicationDbContext context,
        IFieldMappingService fieldMappingService,
        ILogger<FieldMappingTestController> logger)
    {
        _context = context;
        _fieldMappingService = fieldMappingService;
        _logger = logger;
    }

    // GET: /FieldMappingTest
    public async Task<IActionResult> Index()
    {
        // Only load schema subjects - users will be loaded via search API
        var schemaSubjects = await _context.FieldMappings
            .Where(fm => fm.IsActive)
            .Select(fm => fm.TargetSchemaSubject)
            .Distinct()
            .OrderBy(s => s)
            .ToListAsync();

        ViewBag.SchemaSubjects = schemaSubjects;

        return View();
    }

    // POST: /FieldMappingTest/Preview
    [HttpPost]
    public async Task<IActionResult> Preview([FromBody] PreviewFieldMappingRequest request)
    {
        try
        {
            if (request.UserId <= 0)
            {
                return BadRequest(new { error = "Invalid user ID" });
            }

            // Fetch the user with roles
            var user = await _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == request.UserId);

            if (user == null)
            {
                return NotFound(new { error = $"User with ID {request.UserId} not found" });
            }

            // Build complete source data using the service method for consistency
            var sourceData = await _fieldMappingService.BuildCompleteSourceDataAsync(
                user,
                user.GeneratedFields,
                user.EffectivePolicy);

            // Extract role information for context
            var roleIds = user.UserRoles.Select(ur => ur.RoleId).ToList();
            var roleNames = user.UserRoles.Select(ur => ur.Role.RoleName).ToList();

            // Create evaluation context for context-aware transformations
            var evalContext = new PermissionEvaluationContext
            {
                Principal = new PrincipalInfo
                {
                    Id = user.Id,
                    Type = "User",
                    RoleIds = roleIds,
                    RoleNames = roleNames,
                    Attributes = new Dictionary<string, object>
                    {
                        { "email", user.Email ?? "" },
                        { "department", user.Department ?? "" },
                        { "jobTitle", user.JobTitle ?? "" },
                        { "isActive", user.IsActive }
                    }
                },
                TenantId = 1,
                Attributes = new Dictionary<string, object>
                {
                    { "eventType", "manual-preview" },
                    { "hasGeneratedFields", user.GeneratedFields != null }
                }
            };

            // Get field mappings
            var mappingsQuery = _context.FieldMappings
                .Where(fm => fm.EntityType == "User" && 
                            fm.TargetSchemaSubject == request.TargetSchemaSubject);

            if (request.ActiveOnly)
            {
                mappingsQuery = mappingsQuery.Where(fm => fm.IsActive);
            }

            var mappingDtos = await mappingsQuery
                .OrderBy(fm => fm.Priority)
                .ToListAsync();

            if (!mappingDtos.Any())
            {
                return Ok(new PreviewFieldMappingResult
                {
                    User = new UserPreviewInfo
                    {
                        Id = user.Id,
                        FullName = $"{user.FirstName} {user.LastName}",
                        Email = user.Email ?? "",
                        Department = user.Department ?? "",
                        JobTitle = user.JobTitle ?? "",
                        IsActive = user.IsActive,
                        Roles = roleNames
                    },
                    Context = new EvaluationContextPreview
                    {
                        PrincipalId = user.Id,
                        PrincipalType = "User",
                        RoleNames = roleNames,
                        Attributes = evalContext.Principal.Attributes
                    },
                    SourceData = sourceData,
                    TransformedData = sourceData,
                    MappingDetails = new List<FieldMappingDetail>(),
                    Summary = new PreviewSummary
                    {
                        TotalMappings = 0,
                        DirectMappings = 0,
                        CalculatedMappings = 0,
                        SourceFieldCount = sourceData.Count,
                        TransformedFieldCount = sourceData.Count,
                        NewFieldsAdded = new List<string>()
                    }
                });
            }

            // Convert DTOs to FieldMapping entities
            var mappings = mappingDtos.Select(dto => new FieldMapping
            {
                Id = dto.Id,
                EntityType = dto.EntityType,
                TargetSchemaSubject = dto.TargetSchemaSubject,
                SourceFieldName = dto.SourceFieldName,
                TargetFieldName = dto.TargetFieldName,
                MappingType = dto.MappingType,
                CustomExpression = dto.CustomExpression,
                IsDefault = dto.IsDefault,
                Priority = dto.Priority,
                IsActive = dto.IsActive,
                CreatedAt = dto.CreatedAt,
                UpdatedAt = dto.UpdatedAt
            }).ToList();

            // Apply mappings with context
            var transformedData = await _fieldMappingService.ApplyMappingsWithContextAsync(
                sourceData,
                mappings,
                evalContext);

            _logger.LogDebug("Transformed data contains {Count} fields: {Fields}", 
                transformedData.Count, string.Join(", ", transformedData.Keys));

            // Build detailed mapping results
            var mappingDetails = new List<FieldMappingDetail>();
            foreach (var mapping in mappings)
            {
                // Get source value from sourceData (case-insensitive)
                object? sourceValueObj = null;
                if (!string.IsNullOrEmpty(mapping.SourceFieldName))
                {
                    var entry = sourceData.FirstOrDefault(kvp => 
                        string.Equals(kvp.Key, mapping.SourceFieldName, StringComparison.OrdinalIgnoreCase));
                    if (entry.Key != null)
                    {
                        sourceValueObj = entry.Value;
                    }
                }
                var sourceValue = sourceValueObj?.ToString();
                    
                // Try to get target value from transformed data (case-insensitive)
                object? targetValueObj = null;
                var targetEntry = transformedData.FirstOrDefault(kvp => 
                    string.Equals(kvp.Key, mapping.TargetFieldName, StringComparison.OrdinalIgnoreCase));
                if (targetEntry.Key != null)
                {
                    targetValueObj = targetEntry.Value;
                }
                
                // Format target value for display
                var targetValue = targetValueObj != null ? targetValueObj.ToString() : null;
                
                _logger.LogDebug("Mapping {MappingId}: Target={TargetField}, SourceValue={SourceValue}, TargetValue={TargetValue}, Found={Found}", 
                    mapping.Id, mapping.TargetFieldName, sourceValue ?? "null", targetValue ?? "null",
                    targetEntry.Key != null);
                
                var detail = new FieldMappingDetail
                {
                    MappingId = mapping.Id,
                    TargetField = mapping.TargetFieldName,
                    MappingType = mapping.MappingType,
                    SourceField = mapping.SourceFieldName,
                    SourceValue = sourceValue,
                    Expression = mapping.CustomExpression,
                    CalculatedValue = targetValue
                };

                if (mapping.MappingType == "calculated")
                {
                    detail.EvaluationNotes = $"Evaluated with context. User has roles: {string.Join(", ", roleNames)}";
                }
                else if (mapping.MappingType == "direct")
                {
                    detail.EvaluationNotes = sourceValue != targetValue 
                        ? $"Copied from source: '{sourceValue}' → '{targetValue}'"
                        : $"Copied unchanged: '{sourceValue}'";
                }
                else if (mapping.MappingType == "lookup")
                {
                    detail.EvaluationNotes = $"Lookup transformation applied: '{sourceValue}' → '{targetValue}'";
                }
                else if (mapping.MappingType == "rule")
                {
                    detail.EvaluationNotes = $"Rule-based transformation applied";
                }
                else
                {
                    detail.EvaluationNotes = $"Transformation applied";
                }

                mappingDetails.Add(detail);
            }

            // Calculate summary
            var directMappings = mappings.Count(m => m.MappingType == "direct");
            var calculatedMappings = mappings.Count(m => m.MappingType == "calculated");
            var newFields = transformedData.Keys.Except(sourceData.Keys).ToList();

            var result = new PreviewFieldMappingResult
            {
                User = new UserPreviewInfo
                {
                    Id = user.Id,
                    FullName = $"{user.FirstName} {user.LastName}",
                    Email = user.Email ?? "",
                    Department = user.Department ?? "",
                    JobTitle = user.JobTitle ?? "",
                    IsActive = user.IsActive,
                    Roles = roleNames
                },
                Context = new EvaluationContextPreview
                {
                    PrincipalId = user.Id,
                    PrincipalType = "User",
                    RoleNames = roleNames,
                    Attributes = evalContext.Principal.Attributes
                },
                SourceData = sourceData,
                TransformedData = transformedData,
                MappingDetails = mappingDetails,
                Summary = new PreviewSummary
                {
                    TotalMappings = mappings.Count,
                    DirectMappings = directMappings,
                    CalculatedMappings = calculatedMappings,
                    SourceFieldCount = sourceData.Count,
                    TransformedFieldCount = transformedData.Count,
                    NewFieldsAdded = newFields
                }
            };

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during field mapping preview");
            return StatusCode(500, new { error = ex.Message });
        }
    }
}
