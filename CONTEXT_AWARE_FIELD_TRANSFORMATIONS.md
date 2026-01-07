# Context-Aware Field Transformations

## Overview

This implementation enables **policy-aware and role-based field transformations** using a Cedar-like DSL during user sync operations. Field values can be dynamically computed based on:
- User roles and permissions
- Effective policy information
- Department and organizational attributes  
- Custom context data

## 🎯 Quick Start: DRY RUN Example

### Option 1: Web UI (Recommended)

**Interactive testing with visual results:**

1. Start the service:
   ```bash
   cd /Users/jason.yokota/Code/UserManagementService
   dotnet run
   ```

2. Open in browser:
   - **Direct Link**: http://localhost:5003/FieldMappingTest
   - **Or from Home**: http://localhost:5003/ → Click "Test Transformations"

3. Select a user, choose schema, and click "Run Dry Run Test"

**Features:**
- Visual result display with color-coded badges
- Side-by-side source/transformed data comparison
- Highlighted new fields
- Detailed mapping evaluation notes
- No actual data modifications

See [FIELD_MAPPING_TEST_UI_GUIDE.md](FIELD_MAPPING_TEST_UI_GUIDE.md) for complete UI documentation.

### Option 2: Command-Line Script

**Test context-aware transformations via terminal:**

```bash
# Run the interactive dry-run demo
cd /Users/jason.yokota/Code/UserManagementService
./test_context_aware_dry_run.sh
```

### Option 3: Direct API Call

**Test directly via API:**

```bash
# Preview transformations for user ID 1
curl -X POST http://localhost:5003/api/fieldmapping/preview \
  -H "Content-Type: application/json" \
  -d '{"userId": 1, "targetSchemaSubject": "user-changes-value"}' \
  | python3 -m json.tool
```

**Example Output:**
```json
{
  "user": {
    "id": 1,
    "fullName": "System Administrator",
    "email": "admin@system.local",
    "department": "Engineering",
    "jobTitle": "Chief Engineer",
    "isActive": true,
    "roles": ["Administrators", "AllUsers"]
  },
  "context": {
    "principalId": 1,
    "principalType": "User",
    "roleNames": ["Administrators", "AllUsers"],
    "attributes": {
      "email": "admin@system.local",
      "department": "Engineering",
      "jobTitle": "Chief Engineer",
      "isActive": true
    }
  },
  "transformedData": {
    "userId": 1,
    "firstName": "System",
    "lastName": "Administrator",
    "displayNameWithRole": "System Administrator (Admin)",
    "userPriority": "HIGH",
    "roleIndicator": "ADMIN_USER",
    "accessLevel": "ACTIVE",
    "fullProfile": "System Administrator - Chief Engineer (Engineering)"
  },
  "mappingDetails": [
    {
      "mappingId": 48,
      "targetField": "displayNameWithRole",
      "mappingType": "calculated",
      "expression": "if context.principal.roleNames.contains(\"Administrators\") then ...",
      "calculatedValue": "System Administrator (Admin)",
      "evaluationNotes": "Evaluated with context. User has roles: Administrators, AllUsers"
    }
  ],
  "summary": {
    "totalMappings": 6,
    "directMappings": 0,
    "calculatedMappings": 6,
    "sourceFieldCount": 13,
    "transformedFieldCount": 19,
    "newFieldsAdded": ["displayNameWithRole", "userPriority", "roleIndicator", "emailDomain", "accessLevel", "fullProfile"]
  }
}
```

## Architecture

### Key Components

1. **PermissionEvaluationContext** (`Models/PermissionEvaluationContext.cs`)
   - Carries user roles, attributes, and policy context
   - Contains `PrincipalInfo` with role IDs and names
   - Includes custom attributes dictionary for extensibility

2. **Context-Aware Field Mapping** (`Services/FieldMappingService.cs`)
   - `ApplyMappingsWithContextAsync()` method processes mappings with evaluation context
   - Cedar-like expression evaluator supports conditional logic and string operations
   - Handles role-based conditionals like `context.principal.roleNames.contains("Admin")`

3. **User Sync Integration** (`Services/UserSyncService.cs`)
   - Fetches user roles from database before field mapping
   - Builds `PermissionEvaluationContext` with role names and attributes
   - Passes context to field mapping processor for policy-aware transformations

## Cedar-Like Expression Syntax

### Context Variables

- `context.principal.id` - User ID
- `context.principal.type` - Principal type (User, Role, Group)
- `context.principal.roleNames` - List of role names
- `context.principal.roleNames.contains("RoleName")` - Check if user has role
- `context.principal.{attribute}` - Custom attributes (email, department, jobTitle, isActive)
- `context.{attribute}` - Context attributes (eventType, hasGeneratedFields)
- `principal.{fieldName}` - Source data fields (firstName, lastName, etc.)
- `{fieldName}` - Simple field reference

### Operators

- `++` - String concatenation
- `==` - Equality comparison
- `!=` - Inequality comparison
- `if X then Y else Z` - Conditional expression

### Example Expressions

```javascript
// Role-based suffix
if context.principal.roleNames.contains("Administrators") then 
    principal.firstName ++ " " ++ principal.lastName ++ " (Admin)" 
else 
    principal.firstName ++ " " ++ principal.lastName

// Department-based priority
if context.principal.department == "Engineering" then "HIGH" else "NORMAL"

// String concatenation with fields
principal.firstName ++ " " ++ principal.lastName ++ " - " ++ principal.jobTitle ++ " (" ++ principal.department ++ ")"

// Simple field reference
{email}

// Active status check
if context.principal.isActive == "True" then "ACTIVE" else "INACTIVE"
```

## Example Calculated Fields

The `example_calculated_field_mappings.sql` script creates 6 example calculated fields:

1. **displayNameWithRole** - Adds "(Admin)" suffix for administrators
2. **userPriority** - Sets HIGH priority for Engineering department
3. **roleIndicator** - Shows ADMIN_USER or REGULAR_USER badge
4. **emailDomain** - Extracts email (can be enhanced to parse domain)
5. **accessLevel** - Displays ACTIVE or INACTIVE status
6. **fullProfile** - Combines name, job title, and department

## Testing

### 1. Load Example Mappings

```bash
cd /Users/jason.yokota/Code/UserManagementService
docker exec -i inventorypoc-postgres psql -U postgres -d inventorypoc_users < example_calculated_field_mappings.sql
```

### 2. Enable Feature Flags

In `appsettings.Development.json`:
```json
{
  "FeatureFlags": {
    "EnableDynamicEvents": true,
    "EnableFieldMappings": true
  }
}
```

### 3. Run Service and Monitor Logs

```bash
cd /Users/jason.yokota/Code/UserManagementService
dotnet run
```

### 4. Trigger User Update

Update a user to trigger field mapping with context:

```sql
-- Via SQL
UPDATE "Users" 
SET "Department" = 'Engineering', "UpdatedDate" = NOW() 
WHERE "Id" = 1;

-- Or via API at http://localhost:5003/users/1
```

### 5. View Results in Logs

Look for these log messages:
```
Built evaluation context for user 1 with 2 roles: Administrators, AllUsers
Field mappings applied with context: 15 → 21 fields
```

### 6. Check Calculated Field Values

Query to see the transformed data:
```sql
SELECT "Id", "FirstName", "LastName", "Department", "GeneratedFields"
FROM "Users" WHERE "Id" = 1;
```

The `GeneratedFields` JSON will contain your calculated fields:
```json
{
  "displayNameWithRole": "John Doe (Admin)",
  "userPriority": "HIGH",
  "roleIndicator": "ADMIN_USER",
  "emailDomain": "john.doe@example.com",
  "accessLevel": "ACTIVE",
  "fullProfile": "John Doe - Senior Engineer (Engineering)"
}
```

## Database Schema

### FieldMappings Table

```sql
CREATE TABLE "FieldMappings" (
    "Id" SERIAL PRIMARY KEY,
    "EntityType" VARCHAR(50) NOT NULL,
    "TargetSchemaSubject" VARCHAR(200) NOT NULL,
    "SourceFieldName" VARCHAR(100) NULL,  -- NULL for calculated fields
    "TargetFieldName" VARCHAR(100) NOT NULL,
    "MappingType" VARCHAR(20) NOT NULL,  -- 'direct', 'rule', 'calculated'
    "CustomExpression" TEXT NULL,
    "IsDefault" BOOLEAN NOT NULL DEFAULT false,
    "Priority" INTEGER NOT NULL DEFAULT 0,
    "IsActive" BOOLEAN NOT NULL DEFAULT true,
    "CreatedAt" TIMESTAMP NOT NULL,
    "UpdatedAt" TIMESTAMP NULL
);
```

## Extending with Effective Policy

To add effective policy information to the context:

```csharp
// In UserSyncService.PublishAsDynamicEventAsync
if (_policyEvaluationService != null)
{
    var policyResult = await _policyEvaluationService.EvaluatePolicyAsync(
        userEvent.UserId, 
        PolicyEvaluationMode.Synchronous,
        timeout: TimeSpan.FromSeconds(2));
    
    if (policyResult != null && policyResult.Success)
    {
        evalContext.Principal.Attributes["effectivePermissions"] = 
            policyResult.EffectivePermissions;
        
        // Now your expressions can use:
        // context.principal.effectivePermissions.count()
        // context.principal.effectivePermissions.any(p => p.application == "App1")
    }
}
```

## Benefits

1. **Dynamic Transformations** - Field values computed at runtime based on current user state
2. **Policy-Aware** - Transformations can enforce business rules and access policies
3. **Declarative** - Expressions stored in database, no code deployment needed
4. **Auditable** - Changes to field mappings tracked in database
5. **Testable** - Easy to test different expressions without redeployment
6. **Extensible** - Add new context attributes or expression operators as needed

## Next Steps

- Enhance Cedar expression evaluator with more operators (>, <, >=, <=, contains, startsWith, etc.)
- Add function support (toUpper(), toLower(), substring(), etc.)
- Implement caching for evaluation context to improve performance
- Add expression validation UI in field mapping management
- Create integration tests for various expression patterns
- Add metrics/monitoring for field mapping performance
