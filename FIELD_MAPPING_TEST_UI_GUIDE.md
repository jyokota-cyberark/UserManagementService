# Field Mapping Dry Run Test UI Guide

## Overview

The Field Mapping Test UI provides an interactive web interface for testing context-aware field transformations without triggering actual user syncs or Kafka events.

## Accessing the UI

1. **Start the UserManagementService:**
   ```bash
   cd /Users/jason.yokota/Code/UserManagementService
   dotnet run
   ```

2. **Open in browser:**
   - **Home Page**: http://localhost:5003/
   - **Direct Link to Test UI**: http://localhost:5003/FieldMappingTest

3. **From Home Page:**
   - Click the **"Test Transformations"** button on the home page

## Using the Test UI

### Test Configuration

1. **Select User**
   - Choose a user from the dropdown
   - Shows user's name, email, and number of roles
   - Displays first 50 users ordered by ID

2. **Target Schema**
   - Select the schema subject (default: `user-changes-value`)
   - Determines which field mappings are applied

3. **Options**
   - **Active mappings only**: Check to test only active field mappings (default: checked)

4. **Run Test**
   - Click **"Run Dry Run Test"** button
   - Processing indicator appears during execution
   - Results display automatically when complete

### Understanding the Results

#### User Context Section
Displays the selected user's information:
- **ID**: User identifier
- **Name**: Full name
- **Email**: User's email address
- **Department**: User's department
- **Job Title**: User's job title
- **Status**: Active/Inactive badge
- **Roles**: List of assigned roles (shown as badges)

#### Evaluation Context Section
Shows the context used for field transformations:
- **Principal ID**: User ID used in expressions
- **Principal Type**: Usually "User"
- **Role Names**: List of roles available in expressions (e.g., `context.principal.roleNames.contains("Administrators")`)
- **Context Attributes**: Additional attributes available in expressions (department, jobTitle, isActive)
- **Effective Policy**: User's effective policy accessible via `context.source.effectivePolicy` (includes permissions and policy data)

#### Transformation Summary
Statistics about the transformation:
- **Total Mappings**: Number of field mappings executed
- **Direct**: Count of direct field-to-field mappings
- **Calculated**: Count of calculated/expression-based mappings
- **Source Fields**: Number of fields in original user data
- **Transformed Fields**: Number of fields after transformation
- **New Fields Added**: Count and list of fields created by calculated mappings

#### Field Mapping Details Table
Detailed breakdown of each field mapping:
- **Mapping ID**: Database ID of the field mapping
- **Target Field**: Name of the field created/updated
- **Type**: Badge showing "Direct" or "Calculated"
- **Expression**: The Cedar-like expression used (for calculated fields)
- **Calculated Value**: The resulting value after evaluation
- **Notes**: Additional information about the evaluation (e.g., roles used)

#### Data Comparison
Side-by-side view of:
- **Source Data**: Original user fields as JSON
- **Transformed Data**: User fields after applying mappings as JSON
  - New fields are highlighted in green
  - Scrollable view for large datasets

## Example Test Scenarios

### Scenario 1: Test Administrator Role Badge

**Purpose**: Verify that users with "Administrators" role get "(Admin)" suffix

**Steps:**
1. Select a user with Administrator role
2. Schema: `user-changes-value`
3. Run test
4. Look for `displayNameWithRole` field in results
5. **Expected**: Value should include "(Admin)" suffix

**Example Result:**
```json
"displayNameWithRole": "System Administrator (Admin)"
```

### Scenario 2: Test Department-Based Priority

**Purpose**: Verify Engineering department users get HIGH priority

**Steps:**
1. Select a user in Engineering department
2. Run test
3. Look for `userPriority` field
4. **Expected**: Value should be "HIGH"

**Example Result:**
```json
"userPriority": "HIGH"
```

### Scenario 3: Test Role Indicator

**Purpose**: Verify role-based user classification

**Steps:**
1. Select different users (admin and non-admin)
2. Run test for each
3. Compare `roleIndicator` field
4. **Expected**: 
   - Admin user: "ADMIN_USER"
   - Regular user: "REGULAR_USER"

### Scenario 4: Test Effective Policy Access

**Purpose**: Demonstrate accessing user's application permissions from effective policy

**Steps:**
1. Select a user with calculated effective policy
2. Run test
3. Look for policy-aware fields in transformed data
4. Check source data for `effectivePolicy` object

**Available Policy Fields:**
- `context.source.effectivePolicy.authorizedApplications` - List of application IDs user can access
- `context.source.effectivePolicy.permissions` - Array of permission strings per application
- `context.source.effectivePolicy.roleIds` - Inherited role IDs
- `context.source.effectivePolicy.constraints` - Policy constraints (time-based, IP-based, etc.)

**Example Expression:**
```
if context.source.effectivePolicy.permissions.contains("system:admin") 
then "SYSTEM_ADMINISTRATOR" 
else if context.source.effectivePolicy.permissions.contains("write") 
then "EDITOR" 
else "VIEWER"
```

**Example Effective Policy Structure:**
```json
"effectivePolicy": {
  "applications": [
    {
      "applicationId": "a1b2c3d4-e5f6-7890-abcd-ef1234567890",
      "effectivePermissions": ["read", "write", "system:admin", "*"],
      "inheritedFromRoles": [1, 5],
      "policyConstraints": {
        "timeRestriction": null,
        "ipRestriction": null,
        "reason": "User is member of Administrators role"
      }
    }
  ]
}
```

**Use Cases:**
- Show "Admin Badge" for users with `system:admin` permission
- Display access level based on permission hierarchy
- Hide/show UI elements based on application permissions
- Create permission-aware field values for downstream systems

## Features

### Real-Time Preview
- No data modifications
- No Kafka events triggered
- No database updates
- Safe to test production scenarios

### Context Awareness
- Shows exactly which roles are used in evaluation
- Displays all context attributes available to expressions
- Demonstrates how conditionals evaluate based on user data

### Visual Feedback
- Color-coded badges for mapping types
- Highlighted new fields in transformed data
- Clear statistics dashboard
- Scrollable result sections

### Error Handling
- Clear error messages if user not found
- Handles missing field mappings gracefully
- Shows when no mappings are configured

## Troubleshooting

### No Results Displayed
- **Check**: Are there any field mappings configured?
- **Solution**: Run the example SQL script to load test mappings:
  ```bash
  cd /Users/jason.yokota/Code/UserManagementService
  docker exec -i inventorypoc-postgres psql -U postgres -d inventorypoc_users < example_calculated_field_mappings.sql
  ```

### User Not Found Error
- **Check**: Is the user ID valid?
- **Solution**: Verify user exists in database:
  ```sql
  SELECT "Id", "FirstName", "LastName", "Email" FROM "Users" LIMIT 10;
  ```

### Connection Errors
- **Check**: Is the service running on port 5003?
- **Solution**: Verify with `curl http://localhost:5003/`

### Empty Role List
- **Check**: Does the user have any roles assigned?
- **Solution**: Assign roles via Users management page or SQL:
  ```sql
  -- View roles for user
  SELECT u."Id", u."FirstName", u."LastName", r."RoleName"
  FROM "Users" u
  LEFT JOIN "UserRoles" ur ON u."Id" = ur."UserId"
  LEFT JOIN "Roles" r ON ur."RoleId" = r."Id"
  WHERE u."Id" = 1;
  ```

## Technical Details

### API Endpoint
The UI calls this REST endpoint:

**POST** `/FieldMappingTest/Preview`

**Request Body:**
```json
{
  "userId": 1,
  "targetSchemaSubject": "user-changes-value",
  "activeOnly": true
}
```

**Response:**
```json
{
  "user": { ... },
  "context": { ... },
  "sourceData": { ... },
  "transformedData": { ... },
  "mappingDetails": [ ... ],
  "summary": { ... }
}
```

### Browser Requirements
- Modern browser with JavaScript enabled
- Bootstrap 5 support
- Bootstrap Icons

### Performance
- Typical response time: < 1 second
- Handles up to 50+ field mappings efficiently
- Results cached in browser during session

## Next Steps

1. **Test All Calculated Fields**: Run through each example mapping to understand behavior
2. **Create New Mappings**: Add custom field mappings and test them
3. **Test Edge Cases**: Try users with no roles, inactive users, missing departments
4. **Compare Users**: Run tests on different users to see how context affects results
5. **Export Results**: Copy JSON output for documentation or analysis

## Related Documentation

- [CONTEXT_AWARE_FIELD_TRANSFORMATIONS.md](CONTEXT_AWARE_FIELD_TRANSFORMATIONS.md) - Technical implementation details
- [example_calculated_field_mappings.sql](example_calculated_field_mappings.sql) - Example field mappings
- [test_context_aware_dry_run.sh](test_context_aware_dry_run.sh) - Command-line test script
