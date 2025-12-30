using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;

namespace UserManagementService.Services;

public class FieldMappingService : IFieldMappingService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<FieldMappingService> _logger;

    public FieldMappingService(
        ApplicationDbContext context,
        ILogger<FieldMappingService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<List<FieldMappingDto>> GetMappingsAsync(string entityType)
    {
        var mappings = await _context.FieldMappings
            .Include(fm => fm.TransformationRule)
            .Where(fm => fm.EntityType == entityType)
            .OrderBy(fm => fm.Priority)
            .ToListAsync();

        return mappings.Select(MapToDto).ToList();
    }

    public async Task<List<object>> GetSchemaPairsAsync()
    {
        var pairs = await _context.FieldMappings
            .GroupBy(fm => new { fm.EntityType, fm.TargetSchemaSubject })
            .Select(g => new
            {
                EntityType = g.Key.EntityType,
                TargetSchemaSubject = g.Key.TargetSchemaSubject,
                MappingCount = g.Count(),
                ActiveMappingCount = g.Count(m => m.IsActive)
            })
            .ToListAsync();

        return pairs.Cast<object>().ToList();
    }

    public async Task<List<FieldMappingDto>> GetMappingsForPairAsync(string entityType, string targetSchemaSubject)
    {
        var mappings = await _context.FieldMappings
            .Include(fm => fm.TransformationRule)
            .Where(fm => fm.EntityType == entityType && fm.TargetSchemaSubject == targetSchemaSubject)
            .OrderBy(fm => fm.Priority)
            .ToListAsync();

        return mappings.Select(MapToDto).ToList();
    }

    public async Task<FieldMappingDto> GetMappingByIdAsync(int id)
    {
        var mapping = await _context.FieldMappings
            .Include(fm => fm.TransformationRule)
            .FirstOrDefaultAsync(fm => fm.Id == id);

        if (mapping == null)
        {
            throw new KeyNotFoundException($"Field mapping with ID {id} not found");
        }

        return MapToDto(mapping);
    }

    public async Task<FieldMappingDto> CreateMappingAsync(CreateFieldMappingRequest request)
    {
        // Validate mapping type
        if (request.MappingType != MappingTypes.Direct &&
            request.MappingType != MappingTypes.Rule &&
            request.MappingType != MappingTypes.Calculated)
        {
            throw new ArgumentException($"Invalid mapping type: {request.MappingType}");
        }

        // Validate rule-based mapping
        if (request.MappingType == MappingTypes.Rule && !request.TransformationRuleId.HasValue)
        {
            throw new ArgumentException("TransformationRuleId is required for rule-based mappings");
        }

        // Validate calculated mapping
        if (request.MappingType == MappingTypes.Calculated && string.IsNullOrWhiteSpace(request.CustomExpression))
        {
            throw new ArgumentException("CustomExpression is required for calculated mappings");
        }

        // Check for duplicate mapping
        var existing = await _context.FieldMappings
            .FirstOrDefaultAsync(fm => fm.EntityType == request.EntityType
                && fm.TargetSchemaSubject == request.TargetSchemaSubject
                && fm.TargetFieldName == request.TargetFieldName);

        if (existing != null)
        {
            throw new InvalidOperationException($"A mapping for target field '{request.TargetFieldName}' already exists for entity type '{request.EntityType}' and schema '{request.TargetSchemaSubject}'");
        }

        var mapping = new FieldMapping
        {
            EntityType = request.EntityType,
            TargetSchemaSubject = request.TargetSchemaSubject,
            SourceFieldName = request.SourceFieldName,
            TargetFieldName = request.TargetFieldName,
            MappingType = request.MappingType,
            TransformationRuleId = request.TransformationRuleId,
            CustomExpression = request.CustomExpression,
            Priority = request.Priority,
            IsActive = request.IsActive,
            IsDefault = false,
            CreatedAt = DateTime.UtcNow
        };

        _context.FieldMappings.Add(mapping);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Created field mapping {Id} for {EntityType}: {SourceField} -> {TargetField}",
            mapping.Id, mapping.EntityType, mapping.SourceFieldName ?? "(calculated)", mapping.TargetFieldName);

        // Reload with navigation properties
        return await GetMappingByIdAsync(mapping.Id);
    }

    public async Task<FieldMappingDto> UpdateMappingAsync(int id, UpdateFieldMappingRequest request)
    {
        var mapping = await _context.FieldMappings.FindAsync(id);
        if (mapping == null)
        {
            throw new KeyNotFoundException($"Field mapping with ID {id} not found");
        }

        // Update only provided fields
        if (request.SourceFieldName != null)
        {
            mapping.SourceFieldName = request.SourceFieldName;
        }

        if (request.TargetFieldName != null)
        {
            // Check for duplicate
            var existing = await _context.FieldMappings
                .FirstOrDefaultAsync(fm => fm.Id != id && fm.EntityType == mapping.EntityType && fm.TargetFieldName == request.TargetFieldName);

            if (existing != null)
            {
                throw new InvalidOperationException($"A mapping for target field '{request.TargetFieldName}' already exists");
            }

            mapping.TargetFieldName = request.TargetFieldName;
        }

        if (request.MappingType != null)
        {
            mapping.MappingType = request.MappingType;
        }

        if (request.TransformationRuleId.HasValue)
        {
            mapping.TransformationRuleId = request.TransformationRuleId;
        }

        if (request.CustomExpression != null)
        {
            mapping.CustomExpression = request.CustomExpression;
        }

        if (request.Priority.HasValue)
        {
            mapping.Priority = request.Priority.Value;
        }

        if (request.IsActive.HasValue)
        {
            mapping.IsActive = request.IsActive.Value;
        }

        mapping.UpdatedAt = DateTime.UtcNow;
        mapping.IsDefault = false; // Any update marks as custom

        await _context.SaveChangesAsync();

        _logger.LogInformation("Updated field mapping {Id}", id);

        return await GetMappingByIdAsync(id);
    }

    public async Task DeleteMappingAsync(int id)
    {
        var mapping = await _context.FieldMappings.FindAsync(id);
        if (mapping == null)
        {
            throw new KeyNotFoundException($"Field mapping with ID {id} not found");
        }

        _context.FieldMappings.Remove(mapping);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Deleted field mapping {Id}", id);
    }

    public async Task<List<FieldMappingDto>> AutoGenerateDefaultMappingsAsync(string entityType, string targetSchemaSubject, AutoMapRequest request)
    {
        _logger.LogInformation("Auto-generating default mappings for {EntityType} -> {Subject}", entityType, targetSchemaSubject);

        var generatedMappings = new List<FieldMapping>();
        var priority = 0;

        // For each target field, check if source has exact name match (case-insensitive)
        foreach (var targetField in request.TargetSchema)
        {
            var matchingSourceField = request.SourceSchema
                .FirstOrDefault(sf => sf.Name.Equals(targetField.Name, StringComparison.OrdinalIgnoreCase));

            if (matchingSourceField != null)
            {
                // Check if mapping already exists for this specific pair
                var existing = await _context.FieldMappings
                    .FirstOrDefaultAsync(fm => fm.EntityType == entityType
                        && fm.TargetSchemaSubject == targetSchemaSubject
                        && fm.TargetFieldName == targetField.Name);

                if (existing == null)
                {
                    var mapping = new FieldMapping
                    {
                        EntityType = entityType,
                        TargetSchemaSubject = targetSchemaSubject,
                        SourceFieldName = matchingSourceField.Name,
                        TargetFieldName = targetField.Name,
                        MappingType = MappingTypes.Direct,
                        IsDefault = true,
                        IsActive = true,
                        Priority = priority++,
                        CreatedAt = DateTime.UtcNow
                    };

                    generatedMappings.Add(mapping);
                }
            }
        }

        if (generatedMappings.Any())
        {
            _context.FieldMappings.AddRange(generatedMappings);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Generated {Count} default mappings for {EntityType} -> {Subject}",
                generatedMappings.Count, entityType, targetSchemaSubject);
        }

        // Return all mappings for this specific pair
        return await GetMappingsForPairAsync(entityType, targetSchemaSubject);
    }

    public async Task<FieldMappingDto> RevertToDefaultAsync(int mappingId)
    {
        var mapping = await _context.FieldMappings.FindAsync(mappingId);
        if (mapping == null)
        {
            throw new KeyNotFoundException($"Field mapping with ID {mappingId} not found");
        }

        // Revert to direct mapping with same source/target names
        mapping.MappingType = MappingTypes.Direct;
        mapping.TransformationRuleId = null;
        mapping.CustomExpression = null;
        mapping.IsDefault = true;
        mapping.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("Reverted field mapping {Id} to default", mappingId);

        return await GetMappingByIdAsync(mappingId);
    }

    public async Task<bool> ValidateExpressionAsync(string expression, string type)
    {
        // Basic validation - can be extended later
        if (string.IsNullOrWhiteSpace(expression))
        {
            return false;
        }

        // For now, just check it's not empty
        // Future: integrate Cedar DSL parser or JavaScript validator
        return await Task.FromResult(true);
    }

    private FieldMappingDto MapToDto(FieldMapping mapping)
    {
        return new FieldMappingDto
        {
            Id = mapping.Id,
            EntityType = mapping.EntityType,
            TargetSchemaSubject = mapping.TargetSchemaSubject,
            SourceFieldName = mapping.SourceFieldName,
            TargetFieldName = mapping.TargetFieldName,
            MappingType = mapping.MappingType,
            TransformationRuleId = mapping.TransformationRuleId,
            TransformationRuleName = mapping.TransformationRule?.RuleName,
            TransformationRuleType = mapping.TransformationRule?.RuleType,
            IsDefault = mapping.IsDefault,
            CustomExpression = mapping.CustomExpression,
            Priority = mapping.Priority,
            IsActive = mapping.IsActive,
            Status = DetermineStatus(mapping),
            CreatedAt = mapping.CreatedAt,
            UpdatedAt = mapping.UpdatedAt
        };
    }

    private string DetermineStatus(FieldMapping mapping)
    {
        if (!mapping.IsActive)
        {
            return "inactive";
        }

        if (mapping.IsDefault)
        {
            return "default";
        }

        return "custom";
    }
}
