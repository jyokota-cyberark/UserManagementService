using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;

namespace UserManagementService.Services;

public class FieldMappingService : IFieldMappingService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<FieldMappingService> _logger;
    private readonly IConfiguration _configuration;
    
    // Cache mappings for performance
    private readonly Dictionary<string, (List<FieldMapping>, DateTime)> _mappingCache = new();
    private readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(60);

    public FieldMappingService(
        ApplicationDbContext context,
        ILogger<FieldMappingService> logger,
        IConfiguration configuration)
    {
        _context = context;
        _logger = logger;
        _configuration = configuration;
    }
    
    /// <summary>
    /// Build complete source data by combining entity, generated fields, and effective policy
    /// </summary>
    public async Task<Dictionary<string, object?>> BuildCompleteSourceDataAsync(
        User user,
        string? generatedFieldsJson = null,
        string? effectivePolicyJson = null)
    {
        // Use case-insensitive dictionary for field name matching
        var sourceData = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        
        // 1. Add base entity properties
        sourceData["id"] = user.Id;
        sourceData["firstName"] = user.FirstName;
        sourceData["lastName"] = user.LastName;
        sourceData["email"] = user.Email;
        sourceData["phoneNumber"] = user.PhoneNumber;
        sourceData["department"] = user.Department;
        sourceData["jobTitle"] = user.JobTitle;
        sourceData["address"] = user.Address;
        sourceData["city"] = user.City;
        sourceData["country"] = user.Country;
        sourceData["dateOfBirth"] = user.DateOfBirth;
        sourceData["bio"] = user.Bio;
        sourceData["isActive"] = user.IsActive;
        sourceData["createdDate"] = user.CreatedDate;
        sourceData["updatedDate"] = user.UpdatedDate;
        
        // 2. Merge GeneratedFields (transformation results)
        if (!string.IsNullOrEmpty(generatedFieldsJson))
        {
            try
            {
                var generatedFields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                    generatedFieldsJson);
                
                if (generatedFields != null)
                {
                    foreach (var kvp in generatedFields)
                    {
                        sourceData[kvp.Key] = ConvertJsonElement(kvp.Value);
                    }
                    
                    _logger.LogDebug(
                        "Merged {Count} generated fields for user {UserId}",
                        generatedFields.Count, user.Id);
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, 
                    "Error deserializing GeneratedFields for user {UserId}", 
                    user.Id);
            }
        }
        
        // 3. Add EffectivePolicy as nested object
        if (!string.IsNullOrEmpty(effectivePolicyJson))
        {
            try
            {
                var effectivePolicy = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                    effectivePolicyJson);
                
                if (effectivePolicy != null)
                {
                    sourceData["effectivePolicy"] = ConvertJsonElementToDictionary(effectivePolicy);
                    
                    _logger.LogDebug(
                        "Added effective policy for user {UserId}",
                        user.Id);
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, 
                    "Error deserializing EffectivePolicy for user {UserId}", 
                    user.Id);
            }
        }
        
        return sourceData;
    }
    
    /// <summary>
    /// Apply field mappings to transform source data to target schema (without context)
    /// </summary>
    public async Task<Dictionary<string, object?>> ApplyMappingsAsync(
        Dictionary<string, object?> sourceData,
        List<FieldMapping> mappings)
    {
        return await ApplyMappingsWithContextAsync(sourceData, mappings, null);
    }
    
    /// <summary>
    /// Apply field mappings with permission/policy evaluation context
    /// </summary>
    public async Task<Dictionary<string, object?>> ApplyMappingsWithContextAsync(
        Dictionary<string, object?> sourceData,
        List<FieldMapping> mappings,
        PermissionEvaluationContext? context)
    {
        var startTime = DateTime.UtcNow;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        
        // Use case-insensitive dictionary for target field names
        var targetData = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        
        // Extract entity info for history logging
        var entityType = mappings.FirstOrDefault()?.EntityType ?? "Unknown";
        var entityId = sourceData.ContainsKey("id") ? Convert.ToInt32(sourceData["id"]) : 0;
        
        var appliedRules = new List<object>();
        string? errorMessage = null;
        var success = true;
        
        foreach (var mapping in mappings.Where(m => m.IsActive))
        {
            try
            {
                object? value = null;
                
                switch (mapping.MappingType?.ToLower())
                {
                    case "direct":
                        // Copy source field to target field
                        value = GetNestedValue(sourceData, mapping.SourceFieldName);
                        appliedRules.Add(new
                        {
                            mappingId = mapping.Id,
                            type = "direct",
                            sourceField = mapping.SourceFieldName,
                            targetField = mapping.TargetFieldName
                        });
                        break;
                        
                    case "calculated":
                    case "computed":
                        // Evaluate expression with context
                        value = await EvaluateExpressionWithContextAsync(
                            mapping.CustomExpression, 
                            sourceData,
                            context);
                        appliedRules.Add(new
                        {
                            mappingId = mapping.Id,
                            type = "calculated",
                            targetField = mapping.TargetFieldName,
                            expression = mapping.CustomExpression
                        });
                        break;
                        
                    case "rule":
                        // Apply transformation rule (future enhancement)
                        _logger.LogWarning(
                            "Transformation rule mapping not yet implemented for field {Field}",
                            mapping.TargetFieldName);
                        value = GetNestedValue(sourceData, mapping.SourceFieldName);
                        appliedRules.Add(new
                        {
                            mappingId = mapping.Id,
                            type = "rule",
                            sourceField = mapping.SourceFieldName,
                            targetField = mapping.TargetFieldName,
                            status = "not_implemented"
                        });
                        break;
                        
                    default:
                        _logger.LogWarning(
                            "Unknown mapping type '{Type}' for field {Field}",
                            mapping.MappingType, mapping.TargetFieldName);
                        continue;
                }
                
                if (value != null || mapping.MappingType?.ToLower() == "calculated")
                {
                    targetData[mapping.TargetFieldName] = value;
                }
            }
            catch (Exception ex)
            {
                success = false;
                errorMessage = ex.Message;
                _logger.LogError(ex, 
                    "Error applying mapping for target field {Field}",
                    mapping.TargetFieldName);
                
                appliedRules.Add(new
                {
                    mappingId = mapping.Id,
                    targetField = mapping.TargetFieldName,
                    error = ex.Message
                });
            }
        }
        
        sw.Stop();
        
        // Log transformation history
        try
        {
            var history = new TransformationEngine.Integration.Models.TransformationHistory
            {
                EntityType = entityType,
                EntityId = entityId,
                Mode = "FieldMapping",
                RulesApplied = JsonSerializer.Serialize(appliedRules),
                TransformationDuration = sw.ElapsedMilliseconds,
                Success = success,
                ErrorMessage = errorMessage,
                UsedFallback = false,
                CreatedAt = startTime
            };
            
            _context.TransformationHistory.Add(history);
            await _context.SaveChangesAsync();
            
            _logger.LogInformation(
                "Logged transformation history for {EntityType} {EntityId}: {MappingCount} mappings in {Duration}ms",
                entityType, entityId, mappings.Count, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to log transformation history");
        }
        
        _logger.LogDebug(
            "Applied {MappingCount} mappings, produced {FieldCount} target fields",
            mappings.Count, targetData.Count);
        
        return targetData;
    }
    
    /// <summary>
    /// End-to-end transformation: User → Complete Source → Apply Mappings → Target
    /// </summary>
    public async Task<Dictionary<string, object?>> TransformUserToTargetSchemaAsync(
        User user,
        string? targetSchemaSubject = null)
    {
        // Build complete source data
        var sourceData = await BuildCompleteSourceDataAsync(
            user,
            user.GeneratedFields,
            user.EffectivePolicy);
        
        // Get mappings
        var mappings = await GetMappingsForEntityAsync("User", targetSchemaSubject);
        
        if (mappings.Count == 0)
        {
            _logger.LogWarning(
                "No field mappings found for User entity, returning source data as-is");
            return sourceData;
        }
        
        // Apply mappings
        var targetData = await ApplyMappingsAsync(sourceData, mappings);
        
        return targetData;
    }
    
    /// <summary>
    /// Get field mappings for entity type and optional target schema (with caching)
    /// </summary>
    private async Task<List<FieldMapping>> GetMappingsForEntityAsync(
        string entityType,
        string? targetSchemaSubject = null)
    {
        var cacheKey = $"{entityType}:{targetSchemaSubject ?? "default"}";
        
        // Check cache first
        if (_mappingCache.TryGetValue(cacheKey, out var cached))
        {
            if (DateTime.UtcNow - cached.Item2 < _cacheDuration)
            {
                _logger.LogDebug("Cache hit for mappings: {CacheKey}", cacheKey);
                return cached.Item1;
            }
        }
        
        // Query database
        var query = _context.FieldMappings
            .Where(m => m.EntityType == entityType && m.IsActive);
        
        if (!string.IsNullOrEmpty(targetSchemaSubject))
        {
            query = query.Where(m => m.TargetSchemaSubject == targetSchemaSubject);
        }
        
        var mappings = await query
            .OrderBy(m => m.Priority)
            .ToListAsync();
        
        // Update cache
        _mappingCache[cacheKey] = (mappings, DateTime.UtcNow);
        
        _logger.LogInformation(
            "Retrieved {Count} field mappings for {EntityType} (target: {Target})",
            mappings.Count, entityType, targetSchemaSubject ?? "default");
        
        return mappings;
    }
    
    /// <summary>
    /// Get value from nested path like "effectivePolicy.permissions"
    /// </summary>
    private object? GetNestedValue(Dictionary<string, object?> data, string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        
        var parts = path.Split('.');
        object? current = data;
        
        foreach (var part in parts)
        {
            if (current is Dictionary<string, object?> dict)
            {
                // Case-insensitive key lookup
                var entry = dict.FirstOrDefault(kvp => 
                    string.Equals(kvp.Key, part, StringComparison.OrdinalIgnoreCase));
                    
                if (entry.Key == null)
                {
                    _logger.LogDebug("Field '{Field}' not found in dictionary (case-insensitive search)", part);
                    return null;
                }
                
                current = entry.Value;
            }
            else if (current is JsonElement elem)
            {
                if (elem.ValueKind == JsonValueKind.Object && elem.TryGetProperty(part, out var prop))
                {
                    current = ConvertJsonElement(prop);
                }
                else
                {
                    return null;
                }
            }
            else
            {
                return null;
            }
        }
        
        return current;
    }
    
    private async Task<object?> EvaluateExpressionAsync(string? expression, Dictionary<string, object?> sourceData)
    {
        return await EvaluateExpressionWithContextAsync(expression, sourceData, null);
    }
    
    /// <summary>
    /// Evaluate Cedar-like expression with permission evaluation context
    /// </summary>
    private async Task<object?> EvaluateExpressionWithContextAsync(
        string? expression, 
        Dictionary<string, object?> sourceData,
        PermissionEvaluationContext? context)
    {
        if (string.IsNullOrEmpty(expression))
            return null;
            
        var result = expression;
        
        // Replace context.principal.* references with actual values
        if (context != null)
        {
            result = result.Replace("context.principal.id", context.Principal.Id.ToString());
            result = result.Replace("context.principal.type", $"\"{context.Principal.Type}\"");
            
            // Handle role names
            if (context.Principal.RoleNames.Any())
            {
                var rolesStr = string.Join(",", context.Principal.RoleNames.Select(r => $"\"{r}\""));
                result = result.Replace("context.principal.roleNames", $"[{rolesStr}]");
            }
            
            // Handle context.principal.roleNames.contains("RoleName")
            if (result.Contains("context.principal.roleNames.contains("))
            {
                var containsMatch = System.Text.RegularExpressions.Regex.Match(
                    result, @"context\.principal\.roleNames\.contains\(['""]([^'""]+)['""]\)");
                    
                if (containsMatch.Success)
                {
                    var roleName = containsMatch.Groups[1].Value;
                    var hasRole = context.Principal.RoleNames.Contains(roleName);
                    result = result.Replace(containsMatch.Value, hasRole.ToString().ToLower());
                }
            }
            
            // Replace custom attributes from context
            foreach (var kvp in context.Attributes)
            {
                var placeholder = $"context.{kvp.Key}";
                if (result.Contains(placeholder))
                {
                    result = result.Replace(placeholder, kvp.Value?.ToString() ?? "null");
                }
            }
            
            // Replace principal attributes
            foreach (var kvp in context.Principal.Attributes)
            {
                var placeholder = $"context.principal.{kvp.Key}";
                if (result.Contains(placeholder))
                {
                    result = result.Replace(placeholder, $"\"{kvp.Value}\"");
                }
            }
        }
        
        // Replace principal.* references from sourceData
        foreach (var kvp in sourceData)
        {
            // Support both {fieldName} and principal.fieldName syntax
            result = result.Replace($"{{{kvp.Key}}}", kvp.Value?.ToString() ?? "");
            result = result.Replace($"principal.{kvp.Key}", $"\"{kvp.Value}\"");
        }
        
        // Handle simple conditional expressions: if X then Y else Z
        if (result.Contains(" if ") && result.Contains(" then ") && result.Contains(" else "))
        {
            var conditionalMatch = System.Text.RegularExpressions.Regex.Match(
                result, @"if\s+(.+?)\s+then\s+(.+?)\s+else\s+(.+)");
                
            if (conditionalMatch.Success)
            {
                var condition = conditionalMatch.Groups[1].Value.Trim();
                var trueValue = conditionalMatch.Groups[2].Value.Trim().Trim('"');
                var falseValue = conditionalMatch.Groups[3].Value.Trim().Trim('"');
                
                // Evaluate simple conditions
                bool conditionResult = EvaluateSimpleCondition(condition);
                return conditionResult ? trueValue : falseValue;
            }
        }
        
        // Handle string concatenation with ++
        if (result.Contains("++"))
        {
            var parts = result.Split(new[] { "++" }, StringSplitOptions.TrimEntries);
            return string.Join("", parts.Select(p => p.Trim('"', ' ')));
        }
        
        // Remove quotes if it's a quoted string
        result = result.Trim('"');
        
        return result;
    }
    
    /// <summary>
    /// Evaluate simple conditions like "true", "false", "X == Y"
    /// </summary>
    private bool EvaluateSimpleCondition(string condition)
    {
        condition = condition.Trim();
        
        if (condition.Equals("true", StringComparison.OrdinalIgnoreCase))
            return true;
            
        if (condition.Equals("false", StringComparison.OrdinalIgnoreCase))
            return false;
            
        // Handle simple equality checks: "value" == "value"
        if (condition.Contains("=="))
        {
            var parts = condition.Split(new[] { "==" }, StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                var left = parts[0].Trim('"', ' ');
                var right = parts[1].Trim('"', ' ');
                return left.Equals(right, StringComparison.OrdinalIgnoreCase);
            }
        }
        
        // Handle simple inequality checks: "value" != "value"
        if (condition.Contains("!="))
        {
            var parts = condition.Split(new[] { "!=" }, StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                var left = parts[0].Trim('"', ' ');
                var right = parts[1].Trim('"', ' ');
                return !left.Equals(right, StringComparison.OrdinalIgnoreCase);
            }
        }
        
        return false;
    }
    
    /// <summary>
    /// Convert JsonElement to appropriate C# type
    /// </summary>
    private object? ConvertJsonElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt32(out var i) ? i : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => element.EnumerateArray().Select(ConvertJsonElement).ToList(),
            JsonValueKind.Object => ConvertJsonElementToDictionary(element),
            JsonValueKind.Null => null,
            _ => element.ToString()
        };
    }
    
    /// <summary>
    /// Convert JsonElement object to dictionary
    /// </summary>
    private Dictionary<string, object?> ConvertJsonElementToDictionary(JsonElement element)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var prop in element.EnumerateObject())
        {
            dict[prop.Name] = ConvertJsonElement(prop.Value);
        }
        return dict;
    }
    
    /// <summary>
    /// Convert dictionary of JsonElements to dictionary of objects
    /// </summary>
    private Dictionary<string, object?> ConvertJsonElementToDictionary(
        Dictionary<string, JsonElement> source)
    {
        var result = new Dictionary<string, object?>();
        foreach (var kvp in source)
        {
            result[kvp.Key] = ConvertJsonElement(kvp.Value);
        }
        return result;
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
            IsCommitted = false,  // New mappings are pending until committed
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
            IsCommitted = mapping.IsCommitted,
            Status = DetermineStatus(mapping),
            CreatedAt = mapping.CreatedAt,
            UpdatedAt = mapping.UpdatedAt,
            CommittedAt = mapping.CommittedAt,
            CommittedBy = mapping.CommittedBy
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
