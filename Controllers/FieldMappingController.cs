using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class FieldMappingController : ControllerBase
{
    private readonly IEntitySchemaBuilder _schemaBuilder;
    private readonly IFieldMappingService _fieldMappingService;
    private readonly ApplicationDbContext _context;
    private readonly ILogger<FieldMappingController> _logger;

    public FieldMappingController(
        IEntitySchemaBuilder schemaBuilder,
        IFieldMappingService fieldMappingService,
        ApplicationDbContext context,
        ILogger<FieldMappingController> logger)
    {
        _schemaBuilder = schemaBuilder;
        _fieldMappingService = fieldMappingService;
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Gets all available entity types that can be used as source or target for field mappings
    /// </summary>
    /// <returns>List of entity type options</returns>
    [HttpGet("available-entity-types")]
    public ActionResult<List<EntityTypeOption>> GetAvailableEntityTypes()
    {
        try
        {
            var entityTypes = _schemaBuilder.GetAvailableEntityTypes();
            return Ok(entityTypes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving available entity types");
            return StatusCode(500, new { error = "Failed to retrieve entity types", message = ex.Message });
        }
    }

    /// <summary>
    /// Gets the schema (field definitions) for a specific entity type
    /// </summary>
    /// <param name="entityType">The entity type (e.g., "User", "Role")</param>
    /// <returns>List of schema field information</returns>
    [HttpGet("schema/{entityType}")]
    public ActionResult<List<Services.SchemaFieldInfo>> GetSourceSchemaForEntity(string entityType)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(entityType))
            {
                return BadRequest(new { error = "Entity type cannot be empty" });
            }

            var schema = _schemaBuilder.GetSchemaForEntity(entityType);
            
            if (schema == null || schema.Count == 0)
            {
                return NotFound(new { error = $"No schema found for entity type: {entityType}" });
            }

            return Ok(schema);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema for entity type {EntityType}", entityType);
            return StatusCode(500, new { error = $"Failed to retrieve schema for {entityType}", message = ex.Message });
        }
    }

    /// <summary>
    /// Gets the schema for multiple entity types
    /// </summary>
    /// <param name="entityTypes">Comma-separated list of entity types</param>
    /// <returns>Dictionary of entity types and their schemas</returns>
    [HttpGet("schemas")]
    public ActionResult<Dictionary<string, List<Services.SchemaFieldInfo>>> GetMultipleSchemas([FromQuery] string entityTypes)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(entityTypes))
            {
                return BadRequest(new { error = "Entity types cannot be empty" });
            }

            var types = entityTypes.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .ToList();

            var schemas = new Dictionary<string, List<Services.SchemaFieldInfo>>();
            
            foreach (var type in types)
            {
                var schema = _schemaBuilder.GetSchemaForEntity(type);
                if (schema != null && schema.Count > 0)
                {
                    schemas[type] = schema;
                }
            }

            if (schemas.Count == 0)
            {
                return NotFound(new { error = "No schemas found for provided entity types" });
            }

            return Ok(schemas);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving multiple schemas");
            return StatusCode(500, new { error = "Failed to retrieve schemas", message = ex.Message });
        }
    }

    /// <summary>
    /// Health check endpoint for field mapping service
    /// </summary>
    /// <returns>Status information</returns>
    [HttpGet("health")]
    public ActionResult GetHealth()
    {
        try
        {
            var entityTypes = _schemaBuilder.GetAvailableEntityTypes();
            return Ok(new
            {
                status = "healthy",
                timestamp = DateTime.UtcNow,
                availableEntityTypes = entityTypes.Count
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Health check failed");
            return StatusCode(500, new { status = "unhealthy", message = ex.Message });
        }
    }

    // ========== Field Mapping CRUD Endpoints ==========

    /// <summary>
    /// Gets all field mappings for a specific entity type
    /// </summary>
    /// <param name="entityType">The entity type (e.g., "User", "Role")</param>
    /// <returns>List of field mappings with transformation rule details</returns>
    [HttpGet("{entityType}/mappings")]
    public async Task<ActionResult<List<FieldMappingDto>>> GetMappings(string entityType)
    {
        try
        {
            var mappings = await _fieldMappingService.GetMappingsAsync(entityType);
            return Ok(mappings);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving mappings for {EntityType}", entityType);
            return StatusCode(500, new { error = "Failed to retrieve mappings", message = ex.Message });
        }
    }

    /// <summary>
    /// Gets unique schema pairs (EntityType + TargetSchemaSubject combinations)
    /// </summary>
    /// <returns>List of distinct schema pairs with mapping counts</returns>
    [HttpGet("schema-pairs")]
    public async Task<ActionResult> GetSchemaPairs()
    {
        try
        {
            var pairs = await _fieldMappingService.GetSchemaPairsAsync();
            return Ok(pairs);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving schema pairs");
            return StatusCode(500, new { error = "Failed to retrieve schema pairs", message = ex.Message });
        }
    }

    /// <summary>
    /// Gets mappings for a specific schema pair
    /// </summary>
    [HttpGet("{entityType}/mappings/{**targetSchemaSubject}")]
    public async Task<ActionResult<List<FieldMappingDto>>> GetMappingsForPair(string entityType, string targetSchemaSubject)
    {
        try
        {
            // URL decode the subject since it may contain special characters
            var decodedSubject = Uri.UnescapeDataString(targetSchemaSubject);
            _logger.LogInformation("Getting mappings for pair: {EntityType} -> {Subject}", entityType, decodedSubject);
            
            var mappings = await _fieldMappingService.GetMappingsForPairAsync(entityType, decodedSubject);
            return Ok(mappings);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving mappings for pair {EntityType} -> {Subject}", entityType, targetSchemaSubject);
            return StatusCode(500, new { error = "Failed to retrieve mappings", message = ex.Message });
        }
    }

    /// <summary>
    /// Gets a specific field mapping by ID
    /// </summary>
    /// <param name="id">The mapping ID</param>
    /// <returns>Field mapping details</returns>
    [HttpGet("mappings/{id}")]
    public async Task<ActionResult<FieldMappingDto>> GetMapping(int id)
    {
        try
        {
            var mapping = await _fieldMappingService.GetMappingByIdAsync(id);
            return Ok(mapping);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving mapping {Id}", id);
            return StatusCode(500, new { error = "Failed to retrieve mapping", message = ex.Message });
        }
    }

    /// <summary>
    /// Creates a new field mapping
    /// </summary>
    /// <param name="entityType">The entity type</param>
    /// <param name="request">Mapping creation request</param>
    /// <returns>Created field mapping</returns>
    [HttpPost("{entityType}/mappings")]
    public async Task<ActionResult<FieldMappingDto>> CreateMapping(string entityType, [FromBody] CreateFieldMappingRequest request)
    {
        try
        {
            // Ensure entityType matches request
            request.EntityType = entityType;

            var mapping = await _fieldMappingService.CreateMappingAsync(request);
            return CreatedAtAction(nameof(GetMapping), new { id = mapping.Id }, mapping);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating mapping for {EntityType}", entityType);
            return StatusCode(500, new { error = "Failed to create mapping", message = ex.Message });
        }
    }

    /// <summary>
    /// Updates an existing field mapping
    /// </summary>
    /// <param name="id">The mapping ID</param>
    /// <param name="request">Mapping update request</param>
    /// <returns>Updated field mapping</returns>
    [HttpPut("mappings/{id}")]
    public async Task<ActionResult<FieldMappingDto>> UpdateMapping(int id, [FromBody] UpdateFieldMappingRequest request)
    {
        try
        {
            var mapping = await _fieldMappingService.UpdateMappingAsync(id, request);
            return Ok(mapping);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating mapping {Id}", id);
            return StatusCode(500, new { error = "Failed to update mapping", message = ex.Message });
        }
    }

    /// <summary>
    /// Deletes a field mapping
    /// </summary>
    /// <param name="id">The mapping ID</param>
    /// <returns>No content</returns>
    [HttpDelete("mappings/{id}")]
    public async Task<IActionResult> DeleteMapping(int id)
    {
        try
        {
            await _fieldMappingService.DeleteMappingAsync(id);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting mapping {Id}", id);
            return StatusCode(500, new { error = "Failed to delete mapping", message = ex.Message });
        }
    }

    /// <summary>
    /// Auto-generates default direct mappings for fields with matching names
    /// </summary>
    /// <param name="entityType">The entity type</param>
    /// <param name="targetSchemaSubject">The target Kafka schema subject</param>
    /// <param name="request">Source and target schemas</param>
    /// <returns>List of all mappings including newly created defaults</returns>
    [HttpPost("{entityType}/auto-map/{targetSchemaSubject}")]
    public async Task<ActionResult<List<FieldMappingDto>>> AutoMapSameNames(string entityType, string targetSchemaSubject, [FromBody] AutoMapRequest request)
    {
        try
        {
            var mappings = await _fieldMappingService.AutoGenerateDefaultMappingsAsync(entityType, targetSchemaSubject, request);
            return Ok(mappings);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error auto-mapping for {EntityType} -> {Subject}", entityType, targetSchemaSubject);
            return StatusCode(500, new { error = "Failed to auto-map fields", message = ex.Message });
        }
    }

    /// <summary>
    /// Reverts a field mapping back to its default state (direct mapping)
    /// </summary>
    /// <param name="id">The mapping ID</param>
    /// <returns>Reverted field mapping</returns>
    [HttpPost("mappings/{id}/revert")]
    public async Task<ActionResult<FieldMappingDto>> RevertToDefault(int id)
    {
        try
        {
            var mapping = await _fieldMappingService.RevertToDefaultAsync(id);
            return Ok(mapping);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reverting mapping {Id}", id);
            return StatusCode(500, new { error = "Failed to revert mapping", message = ex.Message });
        }
    }

    /// <summary>
    /// Gets available transformation rules for selection in mappings
    /// </summary>
    /// <param name="ruleType">Optional filter by rule type</param>
    /// <param name="entityType">Optional filter by entity type</param>
    /// <returns>List of transformation rules</returns>
    [HttpGet("transformation-rules")]
    public async Task<ActionResult> GetTransformationRules([FromQuery] string? ruleType = null, [FromQuery] string? entityType = null)
    {
        // This endpoint will be implemented in TransformationRulesController
        // For now, return a placeholder response
        return Ok(new { message = "Use /api/transformationrules endpoint" });
    }
    
    /// <summary>
    /// DRY RUN: Preview field mapping transformations with context-aware evaluation
    /// Shows exactly what values would be calculated for a user including role and policy context
    /// </summary>
    /// <param name="request">Preview request with user ID and target schema</param>
    /// <returns>Detailed preview of field transformations</returns>
    [HttpPost("preview")]
    public async Task<ActionResult<PreviewFieldMappingResult>> PreviewFieldMappings([FromBody] PreviewFieldMappingRequest request)
    {
        try
        {
            _logger.LogInformation(
                "Previewing field mappings for User {UserId} -> {Schema}",
                request.UserId, request.TargetSchemaSubject);
            
            // 1. Fetch user with roles
            var user = await _context.Users
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == request.UserId);
            
            if (user == null)
            {
                return NotFound(new { error = $"User {request.UserId} not found" });
            }
            
            var roleNames = user.UserRoles.Select(ur => ur.Role.RoleName).ToList();
            var roleIds = user.UserRoles.Select(ur => ur.RoleId).ToList();
            
            // 2. Build source data from user entity
            var sourceData = new Dictionary<string, object?>
            {
                ["userId"] = user.Id,
                ["firstName"] = user.FirstName,
                ["lastName"] = user.LastName,
                ["email"] = user.Email,
                ["phoneNumber"] = user.PhoneNumber,
                ["department"] = user.Department,
                ["jobTitle"] = user.JobTitle,
                ["address"] = user.Address,
                ["city"] = user.City,
                ["country"] = user.Country,
                ["isActive"] = user.IsActive,
                ["createdDate"] = user.CreatedDate,
                ["updatedDate"] = user.UpdatedDate
            };
            
            // 3. Build evaluation context with role information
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
                        ["email"] = user.Email ?? "",
                        ["department"] = user.Department ?? "",
                        ["jobTitle"] = user.JobTitle ?? "",
                        ["isActive"] = user.IsActive
                    }
                },
                TenantId = 1,
                Timestamp = DateTime.UtcNow,
                Attributes = new Dictionary<string, object>
                {
                    ["previewMode"] = true
                }
            };
            
            // 4. Get field mappings
            var mappings = await _fieldMappingService.GetMappingsForPairAsync(
                "User", 
                request.TargetSchemaSubject);
            
            if (mappings == null || !mappings.Any())
            {
                return Ok(new PreviewFieldMappingResult
                {
                    User = new UserPreviewInfo
                    {
                        Id = user.Id,
                        FullName = user.FullName,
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
                    Summary = new PreviewSummary
                    {
                        TotalMappings = 0,
                        SourceFieldCount = sourceData.Count,
                        TransformedFieldCount = sourceData.Count
                    }
                });
            }
            
            // Filter active mappings if requested
            var filteredMappings = request.ActiveOnly 
                ? mappings.Where(m => m.IsActive).ToList() 
                : mappings;
            
            // 5. Convert to FieldMapping entities
            var fieldMappings = filteredMappings.Select(m => new FieldMapping
            {
                Id = m.Id,
                EntityType = m.EntityType,
                TargetSchemaSubject = m.TargetSchemaSubject,
                SourceFieldName = m.SourceFieldName,
                TargetFieldName = m.TargetFieldName,
                MappingType = m.MappingType,
                TransformationRuleId = m.TransformationRuleId,
                IsActive = m.IsActive,
                CustomExpression = m.CustomExpression,
                Priority = m.Priority
            }).ToList();
            
            // 6. Apply mappings with context
            var transformedData = await _fieldMappingService.ApplyMappingsWithContextAsync(
                sourceData,
                fieldMappings,
                evalContext);
            
            // 7. Build detailed mapping results
            var mappingDetails = new List<FieldMappingDetail>();
            var directCount = 0;
            var calculatedCount = 0;
            
            foreach (var mapping in fieldMappings.OrderBy(m => m.Priority))
            {
                var detail = new FieldMappingDetail
                {
                    MappingId = mapping.Id,
                    TargetField = mapping.TargetFieldName,
                    MappingType = mapping.MappingType ?? "unknown",
                    SourceField = mapping.SourceFieldName,
                    Expression = mapping.CustomExpression
                };
                
                if (transformedData.TryGetValue(mapping.TargetFieldName, out var value))
                {
                    detail.CalculatedValue = value?.ToString();
                    
                    if (mapping.MappingType?.ToLower() == "direct")
                    {
                        directCount++;
                        detail.EvaluationNotes = $"Direct copy from source field '{mapping.SourceFieldName ?? "unknown"}'";
                    }
                    else if (mapping.MappingType?.ToLower() == "calculated" || mapping.MappingType?.ToLower() == "computed")
                    {
                        calculatedCount++;
                        detail.EvaluationNotes = $"Evaluated with context. User has roles: {string.Join(", ", roleNames)}";
                    }
                }
                else
                {
                    detail.EvaluationNotes = "Field not present in output (mapping may have failed or returned null)";
                }
                
                mappingDetails.Add(detail);
            }
            
            // 8. Identify new fields added
            var newFields = transformedData.Keys
                .Where(k => !sourceData.ContainsKey(k))
                .ToList();
            
            // 9. Build result
            var result = new PreviewFieldMappingResult
            {
                User = new UserPreviewInfo
                {
                    Id = user.Id,
                    FullName = user.FullName,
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
                    TotalMappings = fieldMappings.Count,
                    DirectMappings = directCount,
                    CalculatedMappings = calculatedCount,
                    SourceFieldCount = sourceData.Count,
                    TransformedFieldCount = transformedData.Count,
                    NewFieldsAdded = newFields
                }
            };
            
            _logger.LogInformation(
                "Preview complete: {TotalMappings} mappings, {NewFields} new fields added",
                fieldMappings.Count, newFields.Count);
            
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error previewing field mappings for user {UserId}", request.UserId);
            return StatusCode(500, new { error = "Failed to preview field mappings", message = ex.Message });
        }
    }

    /// <summary>
    /// Validates field mappings against target schema and returns missing fields
    /// </summary>
    [HttpPost("validate-and-save")]
    public async Task<IActionResult> ValidateAndSaveMapping(
        [FromBody] ValidateAndSaveMappingRequest request)
    {
        try
        {
            // 1. Validate target schema exists
            var validator = HttpContext.RequestServices.GetRequiredService<ISchemaFieldValidator>();
            var validationResult = await validator.ValidateFieldMappingsAsync(
                request.TargetSchemaSubject,
                new List<FieldMapping> { request.Mapping });
            
            // 2. If there are missing fields, return confirmation prompt
            if (!validationResult.IsValid && validationResult.MissingFields.Any())
            {
                return Ok(new
                {
                    requiresConfirmation = true,
                    missingFields = validationResult.MissingFields,
                    mapping = request.Mapping
                });
            }
            
            // 3. If user confirmed, create the fields first
            if (request.ConfirmSchemaChanges && validationResult.MissingFields.Any())
            {
                var fieldManager = HttpContext.RequestServices.GetRequiredService<ISchemaFieldManager>();
                var newFieldRequests = validationResult.MissingFields.Select(mf => new NewFieldRequest
                {
                    Name = mf.FieldName,
                    Type = request.FieldTypes?.GetValueOrDefault(mf.FieldName) ?? mf.SuggestedType,
                    IsRequired = request.RequiredFields?.Contains(mf.FieldName) ?? false,
                    DefaultValue = request.DefaultValues?.GetValueOrDefault(mf.FieldName),
                    Description = $"Auto-created from field mapping {request.Mapping.Id}"
                }).ToList();
                
                var schemaResult = await fieldManager.AddFieldsToSchemaAsync(
                    request.TargetSchemaSubject,
                    newFieldRequests,
                    User.Identity?.Name ?? "system");
                
                if (!schemaResult.Success)
                {
                    return BadRequest(new
                    {
                        error = "Failed to add fields to schema",
                        details = schemaResult.ErrorMessage
                    });
                }
            }
            
            // 4. Save the field mapping
            _context.FieldMappings.Add(request.Mapping);
            await _context.SaveChangesAsync();
            
            return Ok(new
            {
                success = true,
                mapping = request.Mapping,
                schemaModified = validationResult.MissingFields.Any()
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating and saving field mapping");
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Validates multiple field mappings against target schema
    /// </summary>
    [HttpPost("batch-validate")]
    public async Task<IActionResult> BatchValidateMappings(
        [FromBody] BatchValidateMappingsRequest request)
    {
        try
        {
            var validator = HttpContext.RequestServices.GetRequiredService<ISchemaFieldValidator>();
            var validationResult = await validator.ValidateFieldMappingsAsync(
                request.TargetSchemaSubject,
                request.Mappings);
            
            return Ok(validationResult);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error batch validating field mappings");
            return StatusCode(500, new { error = ex.Message });
        }
    }
    /// <summary>
    /// Batch create multiple fields in a target schema (for committing pending mappings)
    /// </summary>
    [HttpPost("batch-create-fields")]
    public async Task<IActionResult> BatchCreateFields([FromBody] BatchCreateFieldsRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.TargetSchemaSubject))
            {
                return BadRequest(new { error = "Target schema subject is required" });
            }

            if (request.Fields == null || !request.Fields.Any())
            {
                return BadRequest(new { error = "At least one field is required" });
            }

            var fieldManager = HttpContext.RequestServices.GetRequiredService<ISchemaFieldManager>();
            
            var newFieldRequests = request.Fields.Select(f => new NewFieldRequest
            {
                Name = f.FieldName,
                Type = f.FieldType ?? "string",
                IsRequired = f.IsRequired,
                DefaultValue = f.DefaultValue,
                Description = f.Description ?? $"Created from mapping (by {request.ModifiedBy})"
            }).ToList();
            
            var result = await fieldManager.AddFieldsToSchemaAsync(
                request.TargetSchemaSubject,
                newFieldRequests,
                request.ModifiedBy ?? User.Identity?.Name ?? "system");
            
            if (!result.Success)
            {
                return BadRequest(new { 
                    error = "Failed to create fields in schema", 
                    message = result.ErrorMessage
                });
            }

            // Mark all pending mappings for this schema as committed
            var pendingMappings = await _context.FieldMappings
                .Where(fm => fm.TargetSchemaSubject == request.TargetSchemaSubject && !fm.IsCommitted)
                .ToListAsync();

            var committedBy = request.ModifiedBy ?? User.Identity?.Name ?? "system";
            var committedAt = DateTime.UtcNow;

            foreach (var mapping in pendingMappings)
            {
                mapping.IsCommitted = true;
                mapping.CommittedAt = committedAt;
                mapping.CommittedBy = committedBy;
            }

            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Batch created {FieldCount} fields and committed {MappingCount} mappings in schema {SchemaSubject} by {User}",
                request.Fields.Count,
                pendingMappings.Count,
                request.TargetSchemaSubject,
                request.ModifiedBy);

            return Ok(new
            {
                success = true,
                message = "Fields created successfully",
                addedFields = result.AddedFields,
                previousVersion = result.PreviousVersion,
                newVersion = result.NewVersion,
                fieldsCreated = request.Fields.Count,
                mappingsCommitted = pendingMappings.Count
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error batch creating fields in schema {SchemaSubject}", request.TargetSchemaSubject);
            return StatusCode(500, new { error = "Failed to create fields", message = ex.Message });
        }
    }
}

public class ValidateAndSaveMappingRequest
{
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public FieldMapping Mapping { get; set; } = new();
    public bool ConfirmSchemaChanges { get; set; } = false;
    public Dictionary<string, string>? FieldTypes { get; set; }
    public HashSet<string>? RequiredFields { get; set; }
    public Dictionary<string, object>? DefaultValues { get; set; }
}

public class BatchValidateMappingsRequest
{
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public List<FieldMapping> Mappings { get; set; } = new();
}

public class BatchCreateFieldsRequest
{
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public List<BatchFieldRequest> Fields { get; set; } = new();
    public string? ModifiedBy { get; set; }
}

public class BatchFieldRequest
{
    public string FieldName { get; set; } = string.Empty;
    public string? FieldType { get; set; }
    public bool IsRequired { get; set; }
    public object? DefaultValue { get; set; }
    public string? Description { get; set; }
}
