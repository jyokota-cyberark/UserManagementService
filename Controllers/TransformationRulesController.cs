using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using TransformationEngine.Integration.Models;
using TransformationEngine.Integration.ImportExport;
using TransformationEngine.Integration.Evaluators;
using TransformationEngine.Integration.Parser;

namespace UserManagementService.Controllers;

/// <summary>
/// API for managing transformation rules including Permission rules
/// </summary>
[ApiController]
[Route("api/transformation-rules")]
public class TransformationRulesController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IRuleExporter _ruleExporter;
    private readonly IRuleImporter _ruleImporter;
    private readonly IPermissionEvaluator? _permissionEvaluator;
    private readonly ILogger<TransformationRulesController> _logger;

    public TransformationRulesController(
        ApplicationDbContext dbContext,
        IRuleExporter ruleExporter,
        IRuleImporter ruleImporter,
        ILogger<TransformationRulesController> logger,
        IPermissionEvaluator? permissionEvaluator = null)
    {
        _dbContext = dbContext;
        _ruleExporter = ruleExporter;
        _ruleImporter = ruleImporter;
        _logger = logger;
        _permissionEvaluator = permissionEvaluator;
    }

    /// <summary>
    /// Get transformation rules with optional filters
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetRules(
        [FromQuery] string? entityType = null,
        [FromQuery] string? ruleType = null,
        [FromQuery] bool? isActive = null)
    {
        try
        {
            var query = _dbContext.TransformationRules.AsQueryable();

            if (!string.IsNullOrEmpty(entityType))
                query = query.Where(r => r.EntityType == entityType);

            if (!string.IsNullOrEmpty(ruleType))
                query = query.Where(r => r.RuleType == ruleType);

            if (isActive.HasValue)
                query = query.Where(r => r.IsActive == isActive.Value);

            var rules = await query.OrderByDescending(r => r.Priority).ToListAsync();
            return Ok(rules);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting transformation rules");
            return StatusCode(500, new { error = "Error getting rules", message = ex.Message });
        }
    }

    /// <summary>
    /// Get single transformation rule by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetRule(int id)
    {
        try
        {
            var rule = await _dbContext.TransformationRules.FindAsync(id);
            if (rule == null)
                return NotFound(new { error = "Rule not found" });

            return Ok(rule);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting rule {RuleId}", id);
            return StatusCode(500, new { error = "Error getting rule", message = ex.Message });
        }
    }

    /// <summary>
    /// Create new transformation rule
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateRule([FromBody] TransformationRule rule)
    {
        try
        {
            // Validate Permission rules
            if (rule.RuleType == "Permission" && _permissionEvaluator != null)
            {
                var validation = _permissionEvaluator.ValidateRule(rule);
                if (!validation.IsValid)
                {
                    return BadRequest(new { errors = validation.Errors, warnings = validation.Warnings });
                }
            }

            rule.CreatedAt = DateTime.UtcNow;
            rule.UpdatedAt = DateTime.UtcNow;

            _dbContext.TransformationRules.Add(rule);
            await _dbContext.SaveChangesAsync();

            return CreatedAtAction(nameof(GetRule), new { id = rule.Id }, rule);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating rule");
            return StatusCode(500, new { error = "Error creating rule", message = ex.Message });
        }
    }

    /// <summary>
    /// Update existing transformation rule
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateRule(int id, [FromBody] TransformationRule rule)
    {
        try
        {
            var existing = await _dbContext.TransformationRules.FindAsync(id);
            if (existing == null)
                return NotFound(new { error = "Rule not found" });

            // Validate Permission rules
            if (rule.RuleType == "Permission" && _permissionEvaluator != null)
            {
                var validation = _permissionEvaluator.ValidateRule(rule);
                if (!validation.IsValid)
                {
                    return BadRequest(new { errors = validation.Errors, warnings = validation.Warnings });
                }
            }

            existing.RuleName = rule.RuleName;
            existing.Priority = rule.Priority;
            existing.IsActive = rule.IsActive;
            existing.Configuration = rule.Configuration;
            existing.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return Ok(existing);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating rule {RuleId}", id);
            return StatusCode(500, new { error = "Error updating rule", message = ex.Message });
        }
    }

    /// <summary>
    /// Delete transformation rule
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteRule(int id)
    {
        try
        {
            var rule = await _dbContext.TransformationRules.FindAsync(id);
            if (rule == null)
                return NotFound(new { error = "Rule not found" });

            _dbContext.TransformationRules.Remove(rule);
            await _dbContext.SaveChangesAsync();

            return NoContent();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting rule {RuleId}", id);
            return StatusCode(500, new { error = "Error deleting rule", message = ex.Message });
        }
    }

    /// <summary>
    /// Export transformation rules to YAML or JSON
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> ExportRules(
        [FromQuery] string? entityType = null,
        [FromQuery] string? ruleType = null,
        [FromQuery] ImportFormat format = ImportFormat.Yaml,
        [FromQuery] bool includeInactive = false)
    {
        try
        {
            var query = _dbContext.TransformationRules.AsQueryable();

            if (!string.IsNullOrEmpty(entityType))
                query = query.Where(r => r.EntityType == entityType);

            if (!string.IsNullOrEmpty(ruleType))
                query = query.Where(r => r.RuleType == ruleType);

            var rules = await query.ToListAsync();

            var options = new RuleExportOptions
            {
                EntityType = entityType,
                Format = format,
                IncludeInactive = includeInactive
            };

            if (!string.IsNullOrEmpty(ruleType))
            {
                options.RuleTypes = new List<string> { ruleType };
            }

            var content = await _ruleExporter.ExportRulesAsync(rules, options);

            var contentType = format == ImportFormat.Yaml ? "text/yaml" : "application/json";
            var fileName = $"transformation-rules-{entityType ?? "all"}.{(format == ImportFormat.Yaml ? "yaml" : "json")}";

            return File(System.Text.Encoding.UTF8.GetBytes(content), contentType, fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error exporting rules");
            return StatusCode(500, new { error = "Error exporting rules", message = ex.Message });
        }
    }

    /// <summary>
    /// Preview import changes without applying them
    /// </summary>
    [HttpPost("import/preview")]
    public async Task<IActionResult> PreviewImport([FromBody] RuleImportRequest request)
    {
        try
        {
            var existingRules = await GetExistingRulesForImport(request.Options.TargetEntityType);
            var result = await _ruleImporter.PreviewAsync(request, existingRules);

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error previewing import");
            return StatusCode(500, new { error = "Error previewing import", message = ex.Message });
        }
    }

    /// <summary>
    /// Validate import content
    /// </summary>
    [HttpPost("import/validate")]
    public async Task<IActionResult> ValidateImport([FromBody] RuleImportRequest request)
    {
        try
        {
            var existingRules = await GetExistingRulesForImport(request.Options.TargetEntityType);
            var result = await _ruleImporter.ValidateAsync(request, existingRules);

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating import");
            return StatusCode(500, new { error = "Error validating import", message = ex.Message });
        }
    }

    /// <summary>
    /// Import transformation rules from YAML or JSON
    /// </summary>
    [HttpPost("import")]
    public async Task<IActionResult> ImportRules([FromBody] RuleImportRequest request)
    {
        try
        {
            var existingRules = await GetExistingRulesForImport(request.Options.TargetEntityType);
            var (result, rulesToSave) = await _ruleImporter.ImportAsync(request, existingRules);

            if (!result.Success)
            {
                return BadRequest(result);
            }

            // Save rules to database
            foreach (var rule in rulesToSave)
            {
                if (rule.Id == 0)
                {
                    // New rule
                    rule.CreatedAt = DateTime.UtcNow;
                    rule.UpdatedAt = DateTime.UtcNow;
                    _dbContext.TransformationRules.Add(rule);
                }
                else
                {
                    // Update existing
                    rule.UpdatedAt = DateTime.UtcNow;
                    _dbContext.TransformationRules.Update(rule);
                }
            }

            // Handle Replace mode - delete rules not in import
            if (request.Options.Mode == ImportMode.Replace && !string.IsNullOrEmpty(request.Options.TargetEntityType))
            {
                var importedNames = rulesToSave.Select(r => r.RuleName.ToLowerInvariant()).ToHashSet();
                var toDelete = existingRules.Where(r => !importedNames.Contains(r.RuleName.ToLowerInvariant())).ToList();
                _dbContext.TransformationRules.RemoveRange(toDelete);
            }

            await _dbContext.SaveChangesAsync();

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error importing rules");
            return StatusCode(500, new { error = "Error importing rules", message = ex.Message });
        }
    }

    /// <summary>
    /// Validate a Cedar-like policy DSL
    /// </summary>
    [HttpPost("validate-policy")]
    public IActionResult ValidatePolicy([FromBody] PolicyValidationRequest request)
    {
        try
        {
            if (_permissionEvaluator == null)
            {
                return BadRequest(new { error = "Permission evaluator not available" });
            }

            // Create a temporary rule for validation
            var tempRule = new TransformationRule
            {
                RuleName = "temp",
                EntityType = "temp",
                RuleType = "Permission",
                Configuration = System.Text.Json.JsonSerializer.Serialize(new
                {
                    policyDsl = request.PolicyDsl
                })
            };

            var result = _permissionEvaluator.ValidateRule(tempRule);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating policy");
            return Ok(new PolicyValidationResult
            {
                IsValid = false,
                Errors = new List<string> { ex.Message }
            });
        }
    }

    /// <summary>
    /// Test permission rules against sample data
    /// </summary>
    [HttpPost("test")]
    public async Task<IActionResult> TestRules(
        [FromQuery] string entityType,
        [FromBody] PermissionTestRequest request)
    {
        try
        {
            if (_permissionEvaluator == null)
            {
                return BadRequest(new { error = "Permission evaluator not available" });
            }

            var rules = await _dbContext.TransformationRules
                .Where(r => r.EntityType == entityType && r.RuleType == "Permission" && r.IsActive)
                .ToListAsync();

            var context = new PermissionEvaluationContext
            {
                Principal = request.Principal,
                Resource = request.Resource,
                Action = request.Action,
                Timestamp = string.IsNullOrEmpty(request.Timestamp) ? DateTime.UtcNow : DateTime.Parse(request.Timestamp),
                IpAddress = request.IpAddress,
                Attributes = new Dictionary<string, object>()
            };

            var decision = await _permissionEvaluator.EvaluateMultipleAsync(
                rules,
                new Dictionary<string, object?>(),
                context);

            return Ok(decision);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error testing rules");
            return StatusCode(500, new { error = "Error testing rules", message = ex.Message });
        }
    }

    private async Task<List<TransformationRule>> GetExistingRulesForImport(string? targetEntityType)
    {
        var query = _dbContext.TransformationRules.AsQueryable();

        if (!string.IsNullOrEmpty(targetEntityType))
        {
            query = query.Where(r => r.EntityType == targetEntityType);
        }

        return await query.ToListAsync();
    }
}

/// <summary>
/// Request model for policy validation
/// </summary>
public class PolicyValidationRequest
{
    public string PolicyDsl { get; set; } = string.Empty;
}

/// <summary>
/// Request model for testing permission rules
/// </summary>
public class PermissionTestRequest
{
    public PrincipalInfo Principal { get; set; } = new();
    public ResourceInfo Resource { get; set; } = new();
    public string Action { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
    public string? Timestamp { get; set; }
}
