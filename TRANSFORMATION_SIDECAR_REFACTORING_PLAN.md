# Transformation Engine Sidecar Refactoring Plan

## Executive Summary

**Objective**: Replace service-specific field mapping implementations with generic TransformationEngine.Core services using pure sidecar pattern.

**Impact**: 
- Remove 883 lines of duplicate code from UserManagementService
- Remove 249 lines of duplicate code from ApplicationService
- Enable all services (User, Application, Inventory) to use shared transformation capabilities
- Maintain transformation history logging
- Preserve all existing functionality (dry-run tests, UI, calculated fields)

**Timeline**: 8-10 hours total across all services

---

## Current State Analysis

### Architecture Discovery

#### TransformationEngine.Core (Correct Implementation)
**Location**: `/Users/jason.yokota/Code/TransformationService/src/TransformationEngine.Core/`

**Key Components**:
1. **IFieldMappingService** (`Interfaces/IFieldMappingService.cs`)
   ```csharp
   public interface IFieldMappingService
   {
       // Generic methods - work with any entity type
       Task<Dictionary<string, object?>> BuildCompleteSourceDataAsync(
           Dictionary<string, object?> baseData,
           string? generatedFieldsJson = null,
           string? effectivePolicyJson = null);
       
       Task<Dictionary<string, object?>> ApplyMappingsAsync(
           Dictionary<string, object?> sourceData,
           List<FieldMapping> mappings);
       
       Task<Dictionary<string, object?>> ApplyMappingsWithContextAsync(
           Dictionary<string, object?> sourceData,
           List<FieldMapping> mappings,
           PermissionEvaluationContext? context);
       
       Task<List<FieldMappingDto>> GetMappingsForPairAsync(
           string entityType,
           string targetSchemaSubject);
   }
   ```

2. **FieldMappingService** (`Services/FieldMappingService.cs`)
   - Generic implementation (343 lines)
   - Works with `Dictionary<string, object?>` (entity-agnostic)
   - Supports direct, calculated, and rule-based mappings
   - Includes caching (60-min TTL)
   - **DOES NOT LOG TRANSFORMATION HISTORY** (enhancement needed)

3. **FieldMapping Model** (`Models/FieldMapping.cs`)
   ```csharp
   public class FieldMapping
   {
       public int Id { get; set; }
       public string EntityType { get; set; }           // Generic: "User", "Application", "Inventory"
       public string TargetSchemaSubject { get; set; }
       public string? SourceFieldName { get; set; }
       public string TargetFieldName { get; set; }
       public string MappingType { get; set; }          // "direct", "calculated", "rule"
       public string? CustomExpression { get; set; }
       public int Priority { get; set; }
       public bool IsActive { get; set; }
   }
   ```

#### UserManagementService (Duplicate Implementation)
**Location**: `/Users/jason.yokota/Code/UserManagementService/Services/FieldMappingService.cs`

**Problems**:
1. **User-specific interface** (883 lines)
   ```csharp
   // Tightly coupled to User entity
   Task<Dictionary<string, object?>> BuildCompleteSourceDataAsync(
       User user,  // ❌ Not generic!
       string? generatedFieldsJson = null,
       string? effectivePolicyJson = null);
   
   Task<Dictionary<string, object?>> TransformUserToTargetSchemaAsync(
       User user,  // ❌ User-specific!
       string? targetSchemaSubject = null);
   ```

2. **Custom transformation history logging** (added recently)
   - Logs to `TransformationHistory` table
   - Tracks entityType, entityId, mode, duration, success, rules applied
   - ✅ Good feature - needs to be preserved or migrated to Core

3. **Service-specific model** (`Models/FieldMapping.cs`)
   - Duplicates Core model exactly
   - Same schema, different namespace

#### TransformationEngine.Integration (Already Configured!)
**Location**: `/Users/jason.yokota/Code/TransformationService/src/TransformationEngine.Integration/`

**Setup in UserManagementService** (`Program.cs` line 88-96):
```csharp
// Add Transformation Integration
builder.Services.AddTransformationIntegration(builder.Configuration, options =>
{
    options.ConnectionString = defaultConnection;
    options.MigrationsAssembly = "UserManagementService";
    options.EnableSidecar = true;        // ✅ Already enabled!
    options.EnableExternalApi = true;
    options.EnableQueueProcessor = true;
});
```

**Registered Services** (automatically by `AddTransformationIntegration`):
- ✅ `IFieldMappingService` → `FieldMappingService` (from Core)
- ✅ `IDynamicEventBuilder` → `DynamicEventBuilder`
- ✅ `ITransformationCache` → `MemoryTransformationCache`
- ✅ `IHistoryQueryService` → `HistoryQueryService`
- ✅ `IPermissionEvaluator` → `PermissionEvaluator`
- ✅ DbContext: `TransformationIntegrationDbContext` (shared tables)

**Database Tables** (already created):
- `TransformationHistory` (shared across all services)
- `TransformationJobQueue` (shared)
- `TransformationRules` (shared)
- `TransformationConfig` (shared)
- `FieldMappings` (currently per-service, needs migration)

### Current Usage Points

#### UserManagementService
1. **UserSyncService.cs** (line 227-310)
   - Calls `_fieldMappingService.GetMappingsForPairAsync("User", "user-changes-value")`
   - Calls `_fieldMappingService.ApplyMappingsWithContextAsync(sourceData, mappings, context)`
   - ✅ Already using compatible method signatures!

2. **FieldMappingTestController.cs** (line 51-200)
   - Dry-run testing endpoint
   - Calls `_fieldMappingService.BuildCompleteSourceDataAsync(user, ...)`
   - Calls `_fieldMappingService.ApplyMappingsWithContextAsync(...)`
   - ⚠️ Uses User-specific `BuildCompleteSourceDataAsync` - needs adapter

3. **FieldMappingsController.cs** (API CRUD operations)
   - Calls `_fieldMappingService.GetMappingsForPairAsync(...)`
   - Calls `_fieldMappingService.CreateMappingAsync(...)`
   - Calls `_fieldMappingService.UpdateMappingAsync(...)`
   - Calls `_fieldMappingService.DeleteMappingAsync(...)`
   - ✅ Already generic!

---

## Target Architecture

### Desired State

```
┌─────────────────────────────────────────────────────────────────┐
│ TransformationEngine.Core (Generic Implementation)             │
│ ✅ IFieldMappingService                                         │
│ ✅ FieldMappingService (enhanced with history logging)          │
│ ✅ FieldMapping model                                           │
│ ✅ IDynamicEventBuilder                                         │
└─────────────────────────────────────────────────────────────────┘
                              ▲
                              │ All services use this
                              │
┌──────────────────────────────┬──────────────────────────────────┐
│ UserManagementService        │ ApplicationService               │
│ ✅ Extension methods only    │ ✅ Extension methods only        │
│ ✅ User.ToDictionary()       │ ✅ Application.ToDictionary()    │
│ ❌ NO local implementation   │ ❌ NO local implementation       │
└──────────────────────────────┴──────────────────────────────────┘
```

### Shared Database Schema (Recommended: Option A)

```
TransformationIntegrationDbContext (inventorypoc_users database)
├── TransformationHistory (shared - all services)
├── TransformationJobQueue (shared - all services)
├── TransformationRules (shared - all services)
├── FieldMappings (shared - all services)
│   └── Rows filtered by EntityType ("User", "Application", "Inventory")
└── TransformationConfig (shared - all services)
```

**Benefits**:
- Single source of truth for field mappings
- Easy to create cross-service transformations later
- Simplified management and auditing
- TransformationEngine owns the schema

---

## Implementation Plan

### Phase 1: Enhance TransformationEngine.Core (2 hours)

#### Step 1.1: Add Transformation History Logging to Core Service

**File**: `/Users/jason.yokota/Code/TransformationService/src/TransformationEngine.Core/Services/FieldMappingService.cs`

**Current Issue**: Core service does NOT log transformation history

**Changes Needed**:
Add logging to `ApplyMappingsWithContextAsync` method in Core service:

```csharp
public async Task<Dictionary<string, object?>> ApplyMappingsWithContextAsync(
    Dictionary<string, object?> sourceData,
    List<FieldMapping> mappings,
    PermissionEvaluationContext? context)
{
    var startTime = DateTime.UtcNow;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    
    // Extract entity info
    var entityType = mappings.FirstOrDefault()?.EntityType ?? "Unknown";
    var entityId = sourceData.ContainsKey("id") ? Convert.ToInt32(sourceData["id"]) : 0;
    
    var appliedRules = new List<object>();
    string? errorMessage = null;
    var success = true;
    
    // Use case-insensitive dictionary for target field names
    var targetData = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
    
    foreach (var mapping in mappings.Where(m => m.IsActive))
    {
        try
        {
            object? value = null;
            
            switch (mapping.MappingType?.ToLower())
            {
                case "direct":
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
```

**Alternative Approach**: Make history logging optional via dependency injection:
- Add `ITransformationHistoryLogger` interface
- Core service takes optional dependency
- Services can opt-in to logging

---

### Phase 2: Create Compatibility Layer in UserManagementService (1 hour)

#### Step 2.1: Create Entity Extension Methods

**New File**: `/Users/jason.yokota/Code/UserManagementService/Extensions/UserEntityExtensions.cs`

```csharp
using System.Text.Json;
using UserManagementService.Models;

namespace UserManagementService.Extensions;

public static class UserEntityExtensions
{
    /// <summary>
    /// Convert User entity to dictionary for transformation
    /// </summary>
    public static Dictionary<string, object?> ToDictionary(this User user)
    {
        return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = user.Id,
            ["firstName"] = user.FirstName,
            ["lastName"] = user.LastName,
            ["email"] = user.Email,
            ["phoneNumber"] = user.PhoneNumber,
            ["department"] = user.Department,
            ["jobTitle"] = user.JobTitle,
            ["address"] = user.Address,
            ["city"] = user.City,
            ["country"] = user.Country,
            ["dateOfBirth"] = user.DateOfBirth,
            ["bio"] = user.Bio,
            ["isActive"] = user.IsActive,
            ["createdDate"] = user.CreatedDate,
            ["updatedDate"] = user.UpdatedDate
        };
    }
    
    /// <summary>
    /// Merge generated fields and effective policy into base data
    /// </summary>
    public static Dictionary<string, object?> ToCompleteSourceData(
        this User user,
        string? generatedFieldsJson = null,
        string? effectivePolicyJson = null)
    {
        var data = user.ToDictionary();
        
        // Merge generated fields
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
                        data[kvp.Key] = ConvertJsonElement(kvp.Value);
                    }
                }
            }
            catch (JsonException)
            {
                // Log warning but continue
            }
        }
        
        // Add effective policy as nested object
        if (!string.IsNullOrEmpty(effectivePolicyJson))
        {
            try
            {
                var effectivePolicy = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                    effectivePolicyJson);
                
                if (effectivePolicy != null)
                {
                    data["effectivePolicy"] = ConvertJsonElementToDictionary(effectivePolicy);
                }
            }
            catch (JsonException)
            {
                // Log warning but continue
            }
        }
        
        return data;
    }
    
    private static object? ConvertJsonElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Array => element.EnumerateArray().Select(ConvertJsonElement).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(
                p => p.Name, 
                p => ConvertJsonElement(p.Value)),
            _ => element.ToString()
        };
    }
    
    private static Dictionary<string, object?> ConvertJsonElementToDictionary(
        Dictionary<string, JsonElement> source)
    {
        return source.ToDictionary(
            kvp => kvp.Key,
            kvp => ConvertJsonElement(kvp.Value),
            StringComparer.OrdinalIgnoreCase);
    }
}
```

---

### Phase 3: Update Service Registrations (30 minutes)

#### Step 3.1: Verify UserManagementService Program.cs

**File**: `/Users/jason.yokota/Code/UserManagementService/Program.cs`

**Current State** (line 88-96):
```csharp
builder.Services.AddTransformationIntegration(builder.Configuration, options =>
{
    options.ConnectionString = defaultConnection;
    options.MigrationsAssembly = "UserManagementService";
    options.EnableSidecar = true;        // ✅ Already enabled!
    options.EnableExternalApi = true;
    options.EnableQueueProcessor = true;
});
```

**Action**: Verify this already registers `IFieldMappingService` from Core. No changes needed!

**Important**: DO NOT add another registration for `IFieldMappingService`. The `AddTransformationIntegration` call already registers it.

---

### Phase 4: Refactor FieldMappingTestController (1 hour)

#### Step 4.1: Update Dry-Run Test Endpoint

**File**: `/Users/jason.yokota/Code/UserManagementService/Controllers/FieldMappingTestController.cs`

**Lines to change** (~51-70):

**OLD**:
```csharp
// Build complete source data (includes entity + generated fields + policy)
var sourceData = await _fieldMappingService.BuildCompleteSourceDataAsync(
    user,
    user.GeneratedFields,
    user.EffectivePolicy);
```

**NEW**:
```csharp
using UserManagementService.Extensions;  // Add to top of file

// Build complete source data using extension method
var sourceData = user.ToCompleteSourceData(
    user.GeneratedFields,
    user.EffectivePolicy);
```

**No other changes needed** - the `ApplyMappingsWithContextAsync` call is already compatible!

---

### Phase 5: Refactor UserSyncService (1 hour)

#### Step 5.1: Verify UserSyncService Compatibility

**File**: `/Users/jason.yokota/Code/UserManagementService/Services/UserSyncService.cs`

**Check lines 227-310**: The calls to `_fieldMappingService` should already be compatible with Core service.

**If using User-specific methods**: Replace with extension methods as shown in Phase 4.

**Example**:
```csharp
// OLD (if exists):
var sourceData = await _fieldMappingService.BuildCompleteSourceDataAsync(user, ...);

// NEW:
var sourceData = user.ToCompleteSourceData(user.GeneratedFields, user.EffectivePolicy);
```

The `ApplyMappingsWithContextAsync` calls should work as-is.

---

### Phase 6: Database Schema Migration (2 hours)

#### Step 6.1: Assess Current FieldMappings Data

```sql
-- Check UserManagementService
SELECT COUNT(*) as user_mappings 
FROM "FieldMappings" 
WHERE "EntityType" = 'User';

SELECT "Id", "EntityType", "TargetSchemaSubject", "TargetFieldName", "MappingType" 
FROM "FieldMappings" 
WHERE "EntityType" = 'User' 
ORDER BY "Priority";
```

#### Step 6.2: Verify TransformationIntegration Schema Exists

The `AddTransformationIntegration` call should have already created shared tables. Verify:

```sql
SELECT table_schema, table_name 
FROM information_schema.tables 
WHERE table_name IN ('TransformationHistory', 'FieldMappings', 'TransformationConfig');
```

#### Step 6.3: Decision Point

**If FieldMappings already exists in shared schema**: Just update references in code (Phase 7)

**If FieldMappings only exists in service-specific schema**: Create migration to consolidate

---

### Phase 7: Update Code References (30 minutes)

#### Step 7.1: Remove Local IFieldMappingService Interface

**File**: Check if `/Users/jason.yokota/Code/UserManagementService/Services/IFieldMappingService.cs` exists

**If it exists and differs from Core**: Delete it

**Update all using statements**:
```csharp
// OLD:
using UserManagementService.Services;

// NEW:
using TransformationEngine.Core.Interfaces;
```

#### Step 7.2: Conditionally Remove Local FieldMappingService

**File**: `/Users/jason.yokota/Code/UserManagementService/Services/FieldMappingService.cs` (883 lines)

**IMPORTANT**: Only delete this AFTER confirming:
1. ✅ TransformationEngine.Core service has history logging
2. ✅ All references updated to use Core interfaces
3. ✅ Extension methods created
4. ✅ Tests pass

**Create backup first**:
```bash
git checkout -b backup/before-removing-field-mapping-service
git add Services/FieldMappingService.cs
git commit -m "Backup: Local FieldMappingService before deletion"
```

---

### Phase 8: Testing & Validation (2 hours)

#### Test Checklist

**1. Build Test**
```bash
cd /Users/jason.yokota/Code/UserManagementService
dotnet build
# Should succeed with 0 warnings, 0 errors
```

**2. Field Mapping Dry-Run Test UI**
```bash
dotnet run
# Open http://localhost:5003/FieldMappingTest
# Test:
# - Select user with Administrator role
# - Run dry run test
# - Verify displayNameWithRole includes "(Admin)" suffix
# - Verify Source Value column displays
# - Verify Calculated Value shows expected results
```

**3. Transformation History Logging**
```bash
# Edit a user via UI
# Check database:
docker exec -i inventorypoc-postgres psql -U postgres -d inventorypoc_users -c "
SELECT 'Id', 'EntityType', 'EntityId', 'Mode', 'TransformationDuration', 'Success', 'CreatedAt'
FROM \"TransformationHistory\"
WHERE \"Mode\" = 'FieldMapping'
ORDER BY \"CreatedAt\" DESC
LIMIT 5;
"

# Expected: New row with Mode='FieldMapping'
```

**4. Transformation History UI**
```bash
# Open http://localhost:5003/TransformationHistory
# Verify:
# - New transformation appears
# - Statistics update correctly
# - Filter by Mode=FieldMapping works
# - "View Rules" shows JSON of applied mappings
```

**5. User Sync with Kafka**
```bash
# Enable dynamic events in appsettings.json:
# "FeatureFlags": { "EnableDynamicEvents": true }

# Edit user and save
# Verify Kafka topic receives message with transformed data
```

**6. Performance Baseline**
```sql
SELECT 
    "Mode",
    COUNT(*) as "Count",
    AVG("TransformationDuration") as "AvgMs",
    MIN("TransformationDuration") as "MinMs",
    MAX("TransformationDuration") as "MaxMs"
FROM "TransformationHistory"
WHERE "Mode" = 'FieldMapping'
AND "CreatedAt" > NOW() - INTERVAL '1 hour'
GROUP BY "Mode";

-- Target: AvgMs < 10 for simple mappings, < 50 for complex
```

---

### Phase 9: Extend to ApplicationService (2 hours)

#### Step 9.1: Add TransformationIntegration

**File**: `/Users/jason.yokota/Code/ApplicationService/ApplicationManagementService/Program.cs`

```csharp
// Add after database configuration
builder.Services.AddTransformationIntegration(builder.Configuration, options =>
{
    options.ConnectionString = applicationDbConnection;
    options.MigrationsAssembly = "ApplicationManagementService";
    options.EnableSidecar = true;
    options.EnableExternalApi = true;
    options.EnableQueueProcessor = true;
});
```

#### Step 9.2: Create Application Entity Extensions

**New File**: `/Users/jason.yokota/Code/ApplicationService/ApplicationManagementService/Extensions/ApplicationEntityExtensions.cs`

```csharp
// Similar pattern as UserEntityExtensions
public static Dictionary<string, object?> ToDictionary(this Application app)
{
    return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
    {
        ["id"] = app.Id,
        ["name"] = app.Name,
        ["description"] = app.Description,
        // ... other Application properties
    };
}
```

#### Step 9.3: Remove Duplicate FieldMappingService

**Backup first**, then delete `/Users/jason.yokota/Code/ApplicationService/ApplicationManagementService/Services/FieldMappingService.cs`

---

### Phase 10: Rollback Plan

#### Quick Rollback via Git

```bash
cd /Users/jason.yokota/Code/UserManagementService
git revert HEAD~5  # Revert last 5 commits
dotnet build
dotnet run
```

#### Feature Flag Rollback

**Add to appsettings.json**:
```json
{
  "FeatureFlags": {
    "UseTransformationEngineSidecar": true  // Set to false to use local
  }
}
```

**Add to Program.cs**:
```csharp
var useSidecar = builder.Configuration.GetValue<bool>(
    "FeatureFlags:UseTransformationEngineSidecar", 
    true);

if (!useSidecar)
{
    // Restore local implementation temporarily
    builder.Services.AddScoped<IFieldMappingService, 
        UserManagementService.Services.FieldMappingService>();
}
```

---

## Success Criteria

### Functional Requirements
- [ ] All field mapping transformations work identically
- [ ] Dry-run test UI produces same results
- [ ] Calculated fields evaluate correctly
- [ ] Transformation history is logged
- [ ] TransformationHistory UI displays new records
- [ ] User sync to Kafka includes transformed data

### Performance Requirements
- [ ] Simple mappings: < 10ms average
- [ ] Complex mappings: < 50ms average
- [ ] Cache hit rate: > 80%

### Code Quality
- [ ] Zero duplicate implementations
- [ ] All services use TransformationEngine.Core
- [ ] Extension methods provide clean conversion
- [ ] All tests pass

---

## Risk Assessment

### High Risk
1. **Breaking existing transformations**
   - Mitigation: Comprehensive testing
   - Mitigation: Feature flag for rollback

2. **Data loss during schema migration**
   - Mitigation: Backup database first
   - Mitigation: Test in dev environment

### Medium Risk
1. **Performance degradation**
   - Mitigation: Aggressive caching
   - Mitigation: Performance monitoring

2. **Type ambiguity**
   - Mitigation: Delete local models
   - Mitigation: Use fully qualified names

---

## Phase 11: Kafka Schema Field CRUD Operations (3-4 hours)

### Overview

Enable users to create, update, and delete fields in target Kafka schemas directly from the field mapping UI. When saving a field mapping with a target field that doesn't exist in the schema, prompt for confirmation and add the field to the schema automatically.

### Requirements

1. **Pre-save validation**: Check if target field exists in Kafka schema
2. **Confirmation UI**: Modal showing new fields to be created
3. **Schema modification**: Add/update fields in schema registry
4. **Versioning**: Track schema versions when modified
5. **Rollback support**: Ability to revert schema changes
6. **Audit logging**: Record all schema modifications

### Architecture Components

#### 11.1: Schema Field Validation Service

**New File**: `/Users/jason.yokota/Code/UserManagementService/Services/SchemaFieldValidator.cs`

```csharp
using UserManagementService.Services.SchemaRegistry;

namespace UserManagementService.Services;

public interface ISchemaFieldValidator
{
    Task<SchemaValidationResult> ValidateFieldMappingsAsync(
        string targetSchemaSubject,
        List<FieldMapping> mappings);
    
    Task<List<string>> GetExistingFieldsAsync(string targetSchemaSubject);
    
    Task<bool> FieldExistsInSchemaAsync(string targetSchemaSubject, string fieldName);
}

public class SchemaFieldValidator : ISchemaFieldValidator
{
    private readonly ISchemaRegistryService _schemaRegistry;
    private readonly ILogger<SchemaFieldValidator> _logger;
    
    public SchemaFieldValidator(
        ISchemaRegistryService schemaRegistry,
        ILogger<SchemaFieldValidator> logger)
    {
        _schemaRegistry = schemaRegistry;
        _logger = logger;
    }
    
    public async Task<SchemaValidationResult> ValidateFieldMappingsAsync(
        string targetSchemaSubject,
        List<FieldMapping> mappings)
    {
        var result = new SchemaValidationResult
        {
            TargetSchemaSubject = targetSchemaSubject,
            IsValid = true,
            MissingFields = new List<MissingFieldInfo>(),
            ExistingFields = new List<string>()
        };
        
        try
        {
            // Get current schema from registry
            var schemaContent = await _schemaRegistry.GetLatestSchemaAsync(targetSchemaSubject);
            if (string.IsNullOrEmpty(schemaContent))
            {
                result.IsValid = false;
                result.ErrorMessage = $"Schema '{targetSchemaSubject}' not found in registry";
                return result;
            }
            
            // Parse Avro schema to get field names
            var existingFields = await GetExistingFieldsAsync(targetSchemaSubject);
            result.ExistingFields = existingFields;
            
            // Check each mapping's target field
            foreach (var mapping in mappings)
            {
                var fieldExists = existingFields.Any(f => 
                    f.Equals(mapping.TargetFieldName, StringComparison.OrdinalIgnoreCase));
                
                if (!fieldExists)
                {
                    result.MissingFields.Add(new MissingFieldInfo
                    {
                        FieldName = mapping.TargetFieldName,
                        MappingId = mapping.Id,
                        MappingType = mapping.MappingType,
                        SourceFieldName = mapping.SourceFieldName,
                        SuggestedType = InferAvroType(mapping)
                    });
                }
            }
            
            result.IsValid = result.MissingFields.Count == 0;
            
            _logger.LogInformation(
                "Validated {MappingCount} mappings for schema {Schema}: {MissingCount} missing fields",
                mappings.Count, targetSchemaSubject, result.MissingFields.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating field mappings for schema {Schema}", targetSchemaSubject);
            result.IsValid = false;
            result.ErrorMessage = ex.Message;
        }
        
        return result;
    }
    
    public async Task<List<string>> GetExistingFieldsAsync(string targetSchemaSubject)
    {
        var schemaContent = await _schemaRegistry.GetLatestSchemaAsync(targetSchemaSubject);
        if (string.IsNullOrEmpty(schemaContent))
        {
            return new List<string>();
        }
        
        // Parse Avro schema JSON to extract field names
        var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(schemaContent);
        return schema?.Fields?.Select(f => f.Name).ToList() ?? new List<string>();
    }
    
    public async Task<bool> FieldExistsInSchemaAsync(string targetSchemaSubject, string fieldName)
    {
        var existingFields = await GetExistingFieldsAsync(targetSchemaSubject);
        return existingFields.Any(f => 
            f.Equals(fieldName, StringComparison.OrdinalIgnoreCase));
    }
    
    private string InferAvroType(FieldMapping mapping)
    {
        // Infer Avro type based on mapping type and source
        return mapping.MappingType?.ToLower() switch
        {
            "calculated" => "string",  // Default for calculated fields
            "direct" => InferFromSourceField(mapping.SourceFieldName),
            _ => "string"
        };
    }
    
    private string InferFromSourceField(string? sourceFieldName)
    {
        if (string.IsNullOrEmpty(sourceFieldName))
            return "string";
        
        // Simple heuristics - can be enhanced
        if (sourceFieldName.Contains("id", StringComparison.OrdinalIgnoreCase))
            return "int";
        if (sourceFieldName.Contains("date", StringComparison.OrdinalIgnoreCase) ||
            sourceFieldName.Contains("time", StringComparison.OrdinalIgnoreCase))
            return "long";  // Timestamp
        if (sourceFieldName.Contains("active", StringComparison.OrdinalIgnoreCase) ||
            sourceFieldName.Contains("enabled", StringComparison.OrdinalIgnoreCase))
            return "boolean";
        
        return "string";  // Default
    }
}

public class SchemaValidationResult
{
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public bool IsValid { get; set; }
    public string? ErrorMessage { get; set; }
    public List<string> ExistingFields { get; set; } = new();
    public List<MissingFieldInfo> MissingFields { get; set; } = new();
}

public class MissingFieldInfo
{
    public string FieldName { get; set; } = string.Empty;
    public int MappingId { get; set; }
    public string MappingType { get; set; } = string.Empty;
    public string? SourceFieldName { get; set; }
    public string SuggestedType { get; set; } = "string";
}

public class AvroSchemaDefinition
{
    public string Type { get; set; } = "record";
    public string Name { get; set; } = string.Empty;
    public string? Namespace { get; set; }
    public List<AvroFieldDefinition>? Fields { get; set; }
}

public class AvroFieldDefinition
{
    public string Name { get; set; } = string.Empty;
    public object Type { get; set; } = "string";  // Can be string or complex object
    public object? Default { get; set; }
    public string? Doc { get; set; }
}
```

#### 11.2: Schema Field Management Service

**New File**: `/Users/jason.yokota/Code/UserManagementService/Services/SchemaFieldManager.cs`

```csharp
namespace UserManagementService.Services;

public interface ISchemaFieldManager
{
    Task<SchemaFieldOperationResult> AddFieldsToSchemaAsync(
        string targetSchemaSubject,
        List<NewFieldRequest> newFields,
        string modifiedBy);
    
    Task<SchemaFieldOperationResult> UpdateFieldInSchemaAsync(
        string targetSchemaSubject,
        string fieldName,
        UpdateFieldRequest request,
        string modifiedBy);
    
    Task<SchemaFieldOperationResult> RemoveFieldFromSchemaAsync(
        string targetSchemaSubject,
        string fieldName,
        string modifiedBy);
    
    Task<SchemaVersionInfo> GetCurrentSchemaVersionAsync(string targetSchemaSubject);
}

public class SchemaFieldManager : ISchemaFieldManager
{
    private readonly ISchemaRegistryService _schemaRegistry;
    private readonly ILogger<SchemaFieldManager> _logger;
    private readonly ApplicationDbContext _context;
    
    public SchemaFieldManager(
        ISchemaRegistryService schemaRegistry,
        ILogger<SchemaFieldManager> logger,
        ApplicationDbContext context)
    {
        _schemaRegistry = schemaRegistry;
        _logger = logger;
        _context = context;
    }
    
    public async Task<SchemaFieldOperationResult> AddFieldsToSchemaAsync(
        string targetSchemaSubject,
        List<NewFieldRequest> newFields,
        string modifiedBy)
    {
        var result = new SchemaFieldOperationResult
        {
            Success = false,
            TargetSchemaSubject = targetSchemaSubject
        };
        
        try
        {
            // 1. Get current schema
            var currentSchema = await _schemaRegistry.GetLatestSchemaAsync(targetSchemaSubject);
            if (string.IsNullOrEmpty(currentSchema))
            {
                result.ErrorMessage = $"Schema '{targetSchemaSubject}' not found";
                return result;
            }
            
            var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(currentSchema);
            if (schema?.Fields == null)
            {
                result.ErrorMessage = "Invalid schema format";
                return result;
            }
            
            result.PreviousVersion = schema.Name;  // Store for rollback
            
            // 2. Add new fields with default values for compatibility
            foreach (var fieldRequest in newFields)
            {
                // Check if field already exists
                if (schema.Fields.Any(f => f.Name.Equals(fieldRequest.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    _logger.LogWarning("Field {Field} already exists in schema {Schema}", 
                        fieldRequest.Name, targetSchemaSubject);
                    continue;
                }
                
                // Create new field with default value for backward compatibility
                var newField = new AvroFieldDefinition
                {
                    Name = fieldRequest.Name,
                    Type = fieldRequest.IsRequired 
                        ? fieldRequest.Type 
                        : new[] { "null", fieldRequest.Type },  // Union type for optional fields
                    Default = fieldRequest.DefaultValue,
                    Doc = fieldRequest.Description
                };
                
                schema.Fields.Add(newField);
                result.AddedFields.Add(fieldRequest.Name);
                
                _logger.LogInformation(
                    "Added field {Field} ({Type}) to schema {Schema}",
                    fieldRequest.Name, fieldRequest.Type, targetSchemaSubject);
            }
            
            // 3. Register new schema version
            var newSchemaJson = JsonSerializer.Serialize(schema, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            var newVersion = await _schemaRegistry.RegisterSchemaAsync(
                targetSchemaSubject, 
                newSchemaJson);
            
            result.NewVersion = newVersion.ToString();
            result.Success = true;
            
            // 4. Log schema change
            await LogSchemaChangeAsync(
                targetSchemaSubject,
                "ADD_FIELDS",
                result.AddedFields,
                modifiedBy,
                result.PreviousVersion,
                result.NewVersion);
            
            _logger.LogInformation(
                "Successfully added {Count} fields to schema {Schema}, new version: {Version}",
                result.AddedFields.Count, targetSchemaSubject, newVersion);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding fields to schema {Schema}", targetSchemaSubject);
            result.ErrorMessage = ex.Message;
        }
        
        return result;
    }
    
    public async Task<SchemaFieldOperationResult> UpdateFieldInSchemaAsync(
        string targetSchemaSubject,
        string fieldName,
        UpdateFieldRequest request,
        string modifiedBy)
    {
        var result = new SchemaFieldOperationResult
        {
            Success = false,
            TargetSchemaSubject = targetSchemaSubject
        };
        
        try
        {
            // Get current schema
            var currentSchema = await _schemaRegistry.GetLatestSchemaAsync(targetSchemaSubject);
            var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(currentSchema);
            
            if (schema?.Fields == null)
            {
                result.ErrorMessage = "Invalid schema format";
                return result;
            }
            
            // Find and update field
            var field = schema.Fields.FirstOrDefault(f => 
                f.Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase));
            
            if (field == null)
            {
                result.ErrorMessage = $"Field '{fieldName}' not found in schema";
                return result;
            }
            
            // Update field properties (with compatibility checks)
            if (!string.IsNullOrEmpty(request.NewDescription))
            {
                field.Doc = request.NewDescription;
            }
            
            // Type changes are dangerous - require explicit confirmation
            if (!string.IsNullOrEmpty(request.NewType) && request.ConfirmTypeChange)
            {
                field.Type = request.NewType;
                result.ModifiedFields.Add($"{fieldName} (type changed to {request.NewType})");
            }
            
            // Register updated schema
            var newSchemaJson = JsonSerializer.Serialize(schema, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            var newVersion = await _schemaRegistry.RegisterSchemaAsync(
                targetSchemaSubject,
                newSchemaJson);
            
            result.NewVersion = newVersion.ToString();
            result.Success = true;
            
            await LogSchemaChangeAsync(
                targetSchemaSubject,
                "UPDATE_FIELD",
                new List<string> { fieldName },
                modifiedBy,
                result.PreviousVersion,
                result.NewVersion);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating field {Field} in schema {Schema}", 
                fieldName, targetSchemaSubject);
            result.ErrorMessage = ex.Message;
        }
        
        return result;
    }
    
    public async Task<SchemaFieldOperationResult> RemoveFieldFromSchemaAsync(
        string targetSchemaSubject,
        string fieldName,
        string modifiedBy)
    {
        // WARNING: Removing fields is NOT backward compatible!
        // This should only be done with extreme caution
        
        var result = new SchemaFieldOperationResult
        {
            Success = false,
            TargetSchemaSubject = targetSchemaSubject
        };
        
        _logger.LogWarning(
            "Attempting to remove field {Field} from schema {Schema} - this breaks backward compatibility!",
            fieldName, targetSchemaSubject);
        
        // Implementation similar to UpdateFieldInSchemaAsync
        // but removes the field from schema.Fields list
        
        return result;
    }
    
    public async Task<SchemaVersionInfo> GetCurrentSchemaVersionAsync(string targetSchemaSubject)
    {
        var schemaContent = await _schemaRegistry.GetLatestSchemaAsync(targetSchemaSubject);
        var schema = JsonSerializer.Deserialize<AvroSchemaDefinition>(schemaContent);
        
        return new SchemaVersionInfo
        {
            Subject = targetSchemaSubject,
            Schema = schemaContent,
            FieldCount = schema?.Fields?.Count ?? 0,
            Fields = schema?.Fields?.Select(f => f.Name).ToList() ?? new List<string>()
        };
    }
    
    private async Task LogSchemaChangeAsync(
        string schemaSubject,
        string operation,
        List<string> affectedFields,
        string modifiedBy,
        string? previousVersion,
        string? newVersion)
    {
        var changeLog = new SchemaChangeLog
        {
            SchemaSubject = schemaSubject,
            Operation = operation,
            AffectedFields = JsonSerializer.Serialize(affectedFields),
            ModifiedBy = modifiedBy,
            PreviousVersion = previousVersion,
            NewVersion = newVersion,
            Timestamp = DateTime.UtcNow
        };
        
        _context.SchemaChangeLogs.Add(changeLog);
        await _context.SaveChangesAsync();
    }
}

public class NewFieldRequest
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "string";
    public bool IsRequired { get; set; } = false;
    public object? DefaultValue { get; set; }
    public string? Description { get; set; }
}

public class UpdateFieldRequest
{
    public string? NewDescription { get; set; }
    public string? NewType { get; set; }
    public bool ConfirmTypeChange { get; set; } = false;
}

public class SchemaFieldOperationResult
{
    public bool Success { get; set; }
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public string? PreviousVersion { get; set; }
    public string? NewVersion { get; set; }
    public List<string> AddedFields { get; set; } = new();
    public List<string> ModifiedFields { get; set; } = new();
    public List<string> RemovedFields { get; set; } = new();
}

public class SchemaVersionInfo
{
    public string Subject { get; set; } = string.Empty;
    public string Schema { get; set; } = string.Empty;
    public int FieldCount { get; set; }
    public List<string> Fields { get; set; } = new();
}
```

#### 11.3: Database Model for Schema Change Logging

**New File**: `/Users/jason.yokota/Code/UserManagementService/Models/SchemaChangeLog.cs`

```csharp
namespace UserManagementService.Models;

public class SchemaChangeLog
{
    public int Id { get; set; }
    public string SchemaSubject { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;  // ADD_FIELDS, UPDATE_FIELD, REMOVE_FIELD
    public string AffectedFields { get; set; } = string.Empty;  // JSON array
    public string ModifiedBy { get; set; } = string.Empty;
    public string? PreviousVersion { get; set; }
    public string? NewVersion { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
```

**Update ApplicationDbContext**:
```csharp
public DbSet<SchemaChangeLog> SchemaChangeLogs { get; set; }
```

#### 11.4: Field Mappings Controller Enhancement

**File**: `/Users/jason.yokota/Code/UserManagementService/Controllers/FieldMappingsController.cs`

Add new endpoint to validate and create fields:

```csharp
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
        var savedMapping = await _fieldMappingService.CreateMappingAsync(request.Mapping);
        
        return Ok(new
        {
            success = true,
            mapping = savedMapping,
            schemaModified = validationResult.MissingFields.Any()
        });
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Error validating and saving field mapping");
        return StatusCode(500, new { error = ex.Message });
    }
}

[HttpPost("batch-validate")]
public async Task<IActionResult> BatchValidateMappings(
    [FromBody] BatchValidateMappingsRequest request)
{
    var validator = HttpContext.RequestServices.GetRequiredService<ISchemaFieldValidator>();
    var validationResult = await validator.ValidateFieldMappingsAsync(
        request.TargetSchemaSubject,
        request.Mappings);
    
    return Ok(validationResult);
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
```

#### 11.5: UI Enhancement - Confirmation Modal

**File**: `/Users/jason.yokota/Code/UserManagementService/Pages/FieldMappings.cshtml`

Add confirmation modal at the end of the page:

```html
<!-- Schema Field Confirmation Modal -->
<div class="modal fade" id="schemaFieldConfirmModal" tabindex="-1">
    <div class="modal-dialog modal-lg">
        <div class="modal-content">
            <div class="modal-header bg-warning text-dark">
                <h5 class="modal-title">
                    <i class="bi bi-exclamation-triangle"></i> Confirm Schema Changes
                </h5>
                <button type="button" class="btn-close" data-bs-dismiss="modal"></button>
            </div>
            <div class="modal-body">
                <div class="alert alert-info">
                    <i class="bi bi-info-circle"></i>
                    <strong>New Target Fields Detected</strong>
                    <p class="mb-0">
                        The following fields do not exist in the target schema <strong id="confirmTargetSchema"></strong>.
                        They will be automatically created when you save.
                    </p>
                </div>
                
                <table class="table table-sm" id="newFieldsTable">
                    <thead>
                        <tr>
                            <th>Field Name</th>
                            <th>Suggested Type</th>
                            <th>Required?</th>
                            <th>Default Value</th>
                            <th>Description</th>
                        </tr>
                    </thead>
                    <tbody id="newFieldsTableBody">
                        <!-- Dynamically populated -->
                    </tbody>
                </table>
                
                <div class="alert alert-warning">
                    <i class="bi bi-shield-exclamation"></i>
                    <strong>Impact:</strong>
                    <ul class="mb-0">
                        <li>Schema version will be incremented</li>
                        <li>New fields will be optional (nullable) by default for backward compatibility</li>
                        <li>All existing consumers should continue working</li>
                        <li>Change will be logged in audit trail</li>
                    </ul>
                </div>
            </div>
            <div class="modal-footer">
                <button type="button" class="btn btn-secondary" data-bs-dismiss="modal">
                    <i class="bi bi-x-circle"></i> Cancel
                </button>
                <button type="button" class="btn btn-warning" id="confirmSchemaChangesBtn">
                    <i class="bi bi-check-circle"></i> Confirm and Save
                </button>
            </div>
        </div>
    </div>
</div>
```

#### 11.6: JavaScript Enhancement

**File**: `/Users/jason.yokota/Code/UserManagementService/wwwroot/js/field-mappings.js`

Add validation and confirmation logic:

```javascript
// Store pending mapping and validation result
let pendingMapping = null;
let validationResult = null;

// Override save function to include validation
async function saveMappingWithValidation(mapping) {
    try {
        showLoadingIndicator('Validating target schema...');
        
        const response = await fetch('/api/field-mappings/validate-and-save', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                targetSchemaSubject: mapping.targetSchemaSubject,
                mapping: mapping,
                confirmSchemaChanges: false
            })
        });
        
        const result = await response.json();
        
        if (result.requiresConfirmation) {
            // Show confirmation modal
            pendingMapping = mapping;
            validationResult = result;
            showSchemaConfirmationModal(result);
        } else if (result.success) {
            showSuccessMessage('Field mapping saved successfully');
            await loadMappings();
        } else {
            showErrorMessage('Failed to save field mapping: ' + result.error);
        }
    } catch (error) {
        console.error('Error saving mapping:', error);
        showErrorMessage('Error saving field mapping: ' + error.message);
    } finally {
        hideLoadingIndicator();
    }
}

function showSchemaConfirmationModal(result) {
    // Populate modal with missing fields
    document.getElementById('confirmTargetSchema').textContent = 
        pendingMapping.targetSchemaSubject;
    
    const tableBody = document.getElementById('newFieldsTableBody');
    tableBody.innerHTML = '';
    
    result.missingFields.forEach(field => {
        const row = document.createElement('tr');
        row.innerHTML = `
            <td><strong>${field.fieldName}</strong></td>
            <td>
                <select class="form-select form-select-sm field-type" 
                        data-field="${field.fieldName}">
                    <option value="string" ${field.suggestedType === 'string' ? 'selected' : ''}>String</option>
                    <option value="int" ${field.suggestedType === 'int' ? 'selected' : ''}>Integer</option>
                    <option value="long" ${field.suggestedType === 'long' ? 'selected' : ''}>Long</option>
                    <option value="boolean" ${field.suggestedType === 'boolean' ? 'selected' : ''}>Boolean</option>
                    <option value="double" ${field.suggestedType === 'double' ? 'selected' : ''}>Double</option>
                </select>
            </td>
            <td>
                <input type="checkbox" class="form-check-input field-required" 
                       data-field="${field.fieldName}">
            </td>
            <td>
                <input type="text" class="form-control form-control-sm field-default" 
                       data-field="${field.fieldName}" 
                       placeholder="null">
            </td>
            <td>
                <input type="text" class="form-control form-control-sm field-description" 
                       data-field="${field.fieldName}" 
                       placeholder="Field description"
                       value="Created from ${field.mappingType} mapping">
            </td>
        `;
        tableBody.appendChild(row);
    });
    
    // Show modal
    const modal = new bootstrap.Modal(document.getElementById('schemaFieldConfirmModal'));
    modal.show();
}

// Handle confirmation
document.getElementById('confirmSchemaChangesBtn').addEventListener('click', async () => {
    try {
        // Collect field configurations
        const fieldTypes = {};
        const requiredFields = new Set();
        const defaultValues = {};
        
        document.querySelectorAll('.field-type').forEach(select => {
            const fieldName = select.dataset.field;
            fieldTypes[fieldName] = select.value;
        });
        
        document.querySelectorAll('.field-required:checked').forEach(checkbox => {
            requiredFields.add(checkbox.dataset.field);
        });
        
        document.querySelectorAll('.field-default').forEach(input => {
            if (input.value) {
                defaultValues[input.dataset.field] = input.value;
            }
        });
        
        showLoadingIndicator('Creating schema fields and saving mapping...');
        
        const response = await fetch('/api/field-mappings/validate-and-save', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                targetSchemaSubject: pendingMapping.targetSchemaSubject,
                mapping: pendingMapping,
                confirmSchemaChanges: true,
                fieldTypes: fieldTypes,
                requiredFields: Array.from(requiredFields),
                defaultValues: defaultValues
            })
        });
        
        const result = await response.json();
        
        if (result.success) {
            bootstrap.Modal.getInstance(
                document.getElementById('schemaFieldConfirmModal')
            ).hide();
            
            showSuccessMessage(
                `Field mapping saved successfully. ${result.schemaModified ? 'Schema updated.' : ''}`
            );
            await loadMappings();
        } else {
            showErrorMessage('Failed to save: ' + result.error);
        }
    } catch (error) {
        console.error('Error confirming schema changes:', error);
        showErrorMessage('Error: ' + error.message);
    } finally {
        hideLoadingIndicator();
    }
});
```

### Implementation Steps

1. **Day 1**: Create validator and manager services (11.1, 11.2)
2. **Day 2**: Add database model and migrations (11.3)
3. **Day 3**: Enhance API controller (11.4)
4. **Day 4**: Build UI modal and JavaScript (11.5, 11.6)
5. **Day 5**: Testing and refinement

### Testing Checklist

- [ ] Create mapping with existing target field (should save normally)
- [ ] Create mapping with new target field (should show confirmation)
- [ ] Confirm schema changes and verify field added to schema
- [ ] Check schema version incremented
- [ ] Verify SchemaChangeLog entry created
- [ ] Test with multiple new fields at once
- [ ] Test rollback scenario
- [ ] Verify backward compatibility (old consumers still work)
- [ ] Check audit trail in TransformationHistory

### Risk Mitigation

1. **Schema breaking changes**: Only allow additive changes (new fields)
2. **Backward compatibility**: All new fields are optional (nullable)
3. **Confirmation required**: Users must explicitly approve schema changes
4. **Audit trail**: All changes logged in SchemaChangeLog table
5. **Version tracking**: Schema versions tracked for rollback
6. **Type validation**: Suggested types based on heuristics, user can override

### Future Enhancements

- Schema diff viewer (show before/after)
- Bulk field creation from template
- Schema evolution rules (e.g., auto-migrate types)
- Integration with CI/CD for schema deployment
- Schema validation against existing data
- Field deprecation workflow (mark as deprecated before removal)

---

## Key File Locations

### TransformationEngine.Core
- `/Users/jason.yokota/Code/TransformationService/src/TransformationEngine.Core/`
- `Interfaces/IFieldMappingService.cs`
- `Services/FieldMappingService.cs` (343 lines - generic)
- `Models/FieldMapping.cs`

### UserManagementService
- `/Users/jason.yokota/Code/UserManagementService/`
- `Services/FieldMappingService.cs` (883 lines - DELETE THIS)
- `Services/UserSyncService.cs` (line 227-310 - verify compatibility)
- `Controllers/FieldMappingTestController.cs` (line 51-200 - add extension methods)
- `Program.cs` (line 88-96 - already configured!)

### ApplicationService
- `/Users/jason.yokota/Code/ApplicationService/ApplicationManagementService/`
- `Services/FieldMappingService.cs` (249 lines - DELETE THIS)

---

## Next Actions

**Day 1**: Phases 1-3 (Enhancement + Compatibility Layer + Verify DI)
**Day 2**: Phases 4-6 (Refactor Controllers + Services + DB Migration)
**Day 3**: Phases 7-8 (Remove Duplicates + Testing)
**Week 2**: Phase 9 (Extend to ApplicationService)

---

**Version**: 1.0  
**Created**: January 6, 2026  
**Last Updated**: January 6, 2026  
**Status**: Ready for Implementation
