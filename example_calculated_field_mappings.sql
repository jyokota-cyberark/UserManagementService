-- Example Calculated Field Mappings for Context-Aware Transformations
-- These demonstrate how to use policy evaluation context, roles, and Cedar-like expressions

-- Clean up existing test mappings
DELETE FROM "FieldMappings" WHERE "EntityType" = 'User' AND "MappingType" = 'calculated';

-- 1. ROLE-BASED FIELD: Display name with role suffix
INSERT INTO "FieldMappings" (
    "EntityType", 
    "TargetSchemaSubject", 
    "SourceFieldName", 
    "TargetFieldName", 
    "MappingType", 
    "CustomExpression", 
    "IsDefault",
    "Priority", 
    "IsActive",
    "CreatedAt"
) VALUES (
    'User',
    'user-changes-value',
    NULL,  -- Calculated fields don't need source
    'displayNameWithRole',
    'calculated',
    'if context.principal.roleNames.contains("Administrators") then principal.firstName ++ " " ++ principal.lastName ++ " (Admin)" else principal.firstName ++ " " ++ principal.lastName',
    false,
    100,
    true,
    NOW()
);

-- 2. DEPARTMENT-BASED PRIORITY: Compute priority based on department
INSERT INTO "FieldMappings" (
    "EntityType", 
    "TargetSchemaSubject", 
    "SourceFieldName", 
    "TargetFieldName", 
    "MappingType", 
    "CustomExpression", 
    "IsDefault",
    "Priority", 
    "IsActive",
    "CreatedAt"
) VALUES (
    'User',
    'user-changes-value',
    NULL,
    'userPriority',
    'calculated',
    'if context.principal.department == "Engineering" then "HIGH" else "NORMAL"',
    false,
    110,
    true,
    NOW()
);

-- 3. ROLE COUNT INDICATOR: Show if user has multiple roles
INSERT INTO "FieldMappings" (
    "EntityType", 
    "TargetSchemaSubject", 
    "SourceFieldName", 
    "TargetFieldName", 
    "MappingType", 
    "CustomExpression", 
    "IsDefault",
    "Priority", 
    "IsActive",
    "CreatedAt"
) VALUES (
    'User',
    'user-changes-value',
    NULL,
    'roleIndicator',
    'calculated',
    'if context.principal.roleNames.contains("Administrators") then "ADMIN_USER" else "REGULAR_USER"',
    false,
    120,
    true,
    NOW()
);

-- 4. EMAIL DOMAIN EXTRACTION: Extract company domain from email
INSERT INTO "FieldMappings" (
    "EntityType", 
    "TargetSchemaSubject", 
    "SourceFieldName", 
    "TargetFieldName", 
    "MappingType", 
    "CustomExpression", 
    "IsDefault",
    "Priority", 
    "IsActive",
    "CreatedAt"
) VALUES (
    'User',
    'user-changes-value',
    NULL,
    'emailDomain',
    'calculated',
    '{email}',  -- Simple field reference - will be enhanced to extract domain
    false,
    130,
    true,
    NOW()
);

-- 5. ACTIVE STATUS WITH ROLE: Combine active status with role check
INSERT INTO "FieldMappings" (
    "EntityType", 
    "TargetSchemaSubject", 
    "SourceFieldName", 
    "TargetFieldName", 
    "MappingType", 
    "CustomExpression", 
    "IsDefault",
    "Priority", 
    "IsActive",
    "CreatedAt"
) VALUES (
    'User',
    'user-changes-value',
    NULL,
    'accessLevel',
    'calculated',
    'if context.principal.isActive == "True" then "ACTIVE" else "INACTIVE"',
    false,
    140,
    true,
    NOW()
);

-- 6. FULL PROFILE WITH TITLE: Concatenate name, department and job title
INSERT INTO "FieldMappings" (
    "EntityType", 
    "TargetSchemaSubject", 
    "SourceFieldName", 
    "TargetFieldName", 
    "MappingType", 
    "CustomExpression", 
    "IsDefault",
    "Priority", 
    "IsActive",
    "CreatedAt"
) VALUES (
    'User',
    'user-changes-value',
    NULL,
    'fullProfile',
    'calculated',
    'principal.firstName ++ " " ++ principal.lastName ++ " - " ++ principal.jobTitle ++ " (" ++ principal.department ++ ")"',
    false,
    150,
    true,
    NOW()
);

-- Query to see what we just created
SELECT 
    "Id",
    "TargetFieldName",
    LEFT("CustomExpression", 80) as "Expression",
    "Priority",
    "IsActive"
FROM "FieldMappings"
WHERE "EntityType" = 'User' 
  AND "MappingType" = 'calculated'
ORDER BY "Priority";

-- To test, update a user and watch the logs:
-- UPDATE "Users" SET "Department" = 'Engineering', "UpdatedDate" = NOW() WHERE "Id" = 1;
