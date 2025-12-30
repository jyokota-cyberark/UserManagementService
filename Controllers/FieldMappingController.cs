using Microsoft.AspNetCore.Mvc;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class FieldMappingController : ControllerBase
{
    private readonly IEntitySchemaBuilder _schemaBuilder;
    private readonly IFieldMappingService _fieldMappingService;
    private readonly ILogger<FieldMappingController> _logger;

    public FieldMappingController(
        IEntitySchemaBuilder schemaBuilder,
        IFieldMappingService fieldMappingService,
        ILogger<FieldMappingController> logger)
    {
        _schemaBuilder = schemaBuilder;
        _fieldMappingService = fieldMappingService;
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
}
