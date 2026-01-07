# Field Mapping Commit Workflow

## Overview

Field mappings are now created in a **two-phase process** to provide better control over Kafka schema mutations:

1. **Create Phase**: Create and save mappings locally (pending state)
2. **Commit Phase**: Batch commit all pending mappings to Kafka schema registry

This prevents accidental schema modifications and allows reviewing all changes before committing.

---

## Workflow Steps

### 1. Create Mappings (Pending State)

When you click **"Add Mapping"** and save:
- ✅ Mapping is saved to database immediately
- ✅ Appears in UI with visual indicators:
  - **Yellow background** on field items
  - **Dashed yellow connection lines**
  - **"Pending" badge** on source and target fields
- ❌ **NO Kafka schema update** - changes are local only

**Visual Indicators:**
- 🟨 Yellow background = Pending mapping (not yet in Kafka)
- 🟦 Cyan background = New field (will be created on commit)
- ⏱️ "Pending" badge = Uncommitted mapping
- 🆕 "New" badge = Field doesn't exist in Kafka yet

### 2. Review Pending Changes

All pending mappings accumulate in the UI. You can:
- Continue adding more mappings
- Edit existing pending mappings
- Review the visualization before committing
- See which fields will be created in Kafka

### 3. Commit to Kafka (Batch Operation)

When you click **"Commit All Pending"**:

1. **Confirmation Modal Appears** showing:
   - Number of pending mappings
   - List of all mappings to commit (source → target)
   - New fields that will be created in Kafka schema
   - Field types and suggested data types
   - Warning about schema mutation

2. **Safety Checkbox**:
   - Must check "I understand this will modify the Kafka schema"
   - Commit button remains disabled until checked

3. **Commit Process** (on confirmation):
   - Batch creates all new fields in Kafka schema
   - Waits for Kafka to sync (1 second delay)
   - Removes pending status from all mappings
   - Updates UI to show committed state (solid green lines)
   - Reloads schemas to confirm changes

---

## API Endpoints

### Individual Mapping Save (No Kafka Update)

```http
POST /api/fieldmapping/{entityType}/mappings
Content-Type: application/json

{
  "entityType": "User",
  "targetSchemaSubject": "users-kafka-value",
  "sourceFieldName": "FirstName",
  "targetFieldName": "first_name",
  "mappingType": "direct",
  "customExpression": null,
  "priority": 0,
  "isActive": true
}
```

**Response:**
```json
{
  "id": 123,
  "sourceFieldName": "FirstName",
  "targetFieldName": "first_name",
  "mappingType": "direct",
  "isPending": true,
  "isNew": true
}
```

### Batch Commit to Kafka

```http
POST /api/fieldmapping/batch-create-fields
Content-Type: application/json

{
  "targetSchemaSubject": "users-kafka-value",
  "modifiedBy": "admin@example.com",
  "fields": [
    {
      "fieldName": "first_name",
      "fieldType": "string",
      "isRequired": false,
      "defaultValue": null,
      "description": "User's first name from direct mapping"
    },
    {
      "fieldName": "full_name",
      "fieldType": "string",
      "isRequired": false,
      "defaultValue": null,
      "description": "Calculated field combining first and last name"
    }
  ]
}
```

**Response:**
```json
{
  "success": true,
  "message": "Fields created successfully",
  "addedFields": ["first_name", "full_name"],
  "previousVersion": "2",
  "newVersion": "3",
  "fieldsCreated": 2
}
```

---

## Benefits

### Safety
- ⚠️ **Explicit confirmation** required before modifying Kafka schema
- 📋 **Review all changes** before committing
- 🔙 **Undo friendly**: Delete pending mappings without touching Kafka

### Efficiency
- 📦 **Batch operations** reduce Kafka schema version churn
- ⚡ **Single schema update** instead of many individual updates
- 🔄 **Fewer version conflicts** with concurrent users

### Visibility
- 👁️ **Clear visual distinction** between pending and committed
- 📊 **See what will change** before it happens
- ✅ **Audit trail** of what was committed when

---

## UI Components

### Pending Mapping Indicators

```css
/* Pending field styling */
.field-item.pending-mapping {
    background-color: #fff8e1;
    border-left: 3px solid #ffc107;
}

/* New field styling */
.field-item.new-field {
    background-color: #e0f7fa;
    border-left: 3px solid #00bcd4;
    animation: pulse 2s infinite;
}

/* Pending connection line */
.connection-line.pending {
    stroke: #ffc107;
    stroke-dasharray: 5, 5;
    animation: dash 1s linear infinite;
}
```

### Badges

- `<span class="badge bg-warning">⏱️ Pending</span>` - Uncommitted mapping
- `<span class="badge bg-info">🆕 New</span>` - Field will be created

### Commit Button

```html
<button class="btn btn-warning btn-sm" id="saveAllMappingsBtn" 
        title="Commit all pending mappings to Kafka schema">
    <i class="bi bi-cloud-upload"></i>
    Commit All Pending
</button>
```

---

## Database Schema

### Tracking Pending Status

Pending status is tracked in **client-side state** only (not persisted to database). This means:
- Refresh the page → pending status is lost
- All saved mappings appear as "pending" until first commit
- Consider adding `is_committed` column to `FieldMappings` table for persistent tracking

**Future Enhancement:**
```sql
ALTER TABLE "FieldMappings" 
ADD COLUMN is_committed BOOLEAN DEFAULT FALSE;

ALTER TABLE "FieldMappings"
ADD COLUMN committed_at TIMESTAMP NULL;

ALTER TABLE "FieldMappings"
ADD COLUMN committed_by VARCHAR(255) NULL;
```

---

## Error Handling

### Kafka Connection Failed
If Kafka schema registry is unavailable:
- Mappings remain in pending state
- Error message displayed: "Failed to create fields in schema"
- Retry by clicking "Commit All Pending" again

### Field Already Exists
If a field already exists in Kafka:
- No error - field is skipped
- Other fields are still created
- Success message shows only newly added fields

### Validation Errors
If field creation fails validation:
- Entire batch is rolled back
- Error message shows which field caused the issue
- Fix the mapping and retry commit

---

## Testing the Workflow

### Test Scenario 1: Single Mapping

1. Navigate to Field Mappings page
2. Select a schema pair (e.g., User → users-kafka-value)
3. Click "Add Mapping"
4. Fill in:
   - Source: `Email`
   - Target: `email_address`
   - Type: Direct
5. Click "Save Mapping"
6. **Expected**: Yellow dashed line, "Pending" badge
7. Click "Commit All Pending"
8. **Expected**: Confirmation modal appears
9. Check the confirmation checkbox
10. Click "Commit Changes"
11. **Expected**: Solid green line, no badges, success message

### Test Scenario 2: Multiple Mappings

1. Create 3 mappings without committing:
   - FirstName → first_name
   - LastName → last_name
   - FullName (calculated) → full_name
2. **Expected**: All 3 show as pending with yellow indicators
3. Click "Commit All Pending"
4. **Expected**: Modal shows 3 mappings and 3 new fields
5. Confirm and commit
6. **Expected**: All become solid green lines

### Test Scenario 3: Calculated Field

1. Add mapping with custom expression:
   - Type: Calculated
   - Expression: `source.FirstName + " " + source.LastName`
   - Target: `display_name`
2. **Expected**: Shows as pending
3. Commit
4. **Expected**: New string field "display_name" created in Kafka

---

## Migration Guide

### Updating Existing Code

If you have existing mapping creation code that relies on immediate Kafka updates:

**Before:**
```javascript
await saveMapping(); // Automatically created Kafka field
// Field immediately available for use
```

**After:**
```javascript
await saveMapping(); // Only saves to database (pending)
// ... create more mappings ...
await commitAllPendingMappings(); // Batch create all fields in Kafka
// Now fields are available
```

### For API Consumers

If you're calling the API programmatically:

```javascript
// Old workflow (deprecated)
for (const mapping of mappings) {
  await POST('/api/fieldmapping/User/mappings', mapping);
  // Each call created Kafka field
}

// New workflow (recommended)
for (const mapping of mappings) {
  await POST('/api/fieldmapping/User/mappings', mapping);
  // Just saves to database
}

// Batch commit at the end
await POST('/api/fieldmapping/batch-create-fields', {
  targetSchemaSubject: 'users-kafka-value',
  fields: [/* all new fields */],
  modifiedBy: 'api-client'
});
```

---

## Troubleshooting

### Issue: Mappings don't show as pending after page refresh

**Cause**: Pending state is client-side only  
**Solution**: Implement server-side `is_committed` flag (see Database Schema section)

### Issue: Commit button disabled

**Cause**: Confirmation checkbox not checked  
**Solution**: Check the "I understand..." checkbox in the modal

### Issue: No pending mappings found

**Cause**: All mappings already committed or none created  
**Solution**: Create new mappings first, they will show as pending

### Issue: Kafka schema version conflict

**Cause**: Another user modified schema between save and commit  
**Solution**: Reload schemas and retry commit - new version will be used

---

## Best Practices

1. **Review Before Committing**: Always check the confirmation modal details
2. **Batch Related Changes**: Create all related mappings before committing
3. **Test Expressions First**: Use dry-run test before creating calculated mappings
4. **Document Field Types**: Specify appropriate types in the commit modal
5. **Coordinate with Team**: Communicate before committing large schema changes

---

## Related Documentation

- [Field Mapping Test UI Guide](FIELD_MAPPING_TEST_UI_GUIDE.md)
- [Field Mapping UI Implementation Summary](FIELD_MAPPING_UI_IMPLEMENTATION_SUMMARY.md)
- [Authorization Flow Diagram](AUTHORIZATION_FLOW_DIAGRAM.md)
