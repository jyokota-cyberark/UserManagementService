# Field Mapping Refactoring Plan

## Issues Identified

### 1. Sync History Not Showing Data
**Problem**: Sync history page exists but may not be showing data
**Root Cause**: Need to verify if sync logging calls are being made consistently

**Investigation Needed**:
- Check if `ISyncHistoryService.LogSyncAsync()` is being called in user sync operations
- Verify database table exists and has data
- Check if filtering/display logic is working

**Fix Plan**:
```sql
-- Verify table exists and has data
SELECT COUNT(*) FROM "SyncHistory";
SELECT * FROM "SyncHistory" ORDER BY "Timestamp" DESC LIMIT 10;
```

### 2. SeedDataset Table Purpose
**Current Use**: Performance testing feature
**Dependencies**: 
- `PerformanceTestRun` model references it
- Used in `/PerformanceTesting` page
- Stores test scenarios (Small/Medium/Large datasets)

**Recommendation**: KEEP IT - Required for performance testing functionality

**Alternative**: If performance testing is not needed, can remove:
- `SeedDataset` model
- `PerformanceTestRun.SeedDatasetId` foreign key
- Related migrations

### 3. Add Dry Run Test Button to Field Mappings Page
**Goal**: Quick access to test transformations while editing mappings

**Implementation Plan**:

#### A. Add Test Button to Field Mappings UI
Location: `/Pages/FieldMappings.cshtml`

Add button in schema pair header:
```html
<div class="d-flex justify-content-between align-items-center">
    <h3>User → user-changes-value</h3>
    <button class="btn btn-sm btn-success" onclick="openDryRunTest()">
        <i class="bi bi-play-circle"></i> Test Transformations
    </button>
</div>
```

#### B. Modal or Inline Test UI
**Option 1**: Open test UI in modal with user search
**Option 2**: Link to test page with schema pre-selected
**Option 3**: Inline compact test view

**Recommended**: Option 1 (Modal) for seamless experience

#### C. JavaScript Implementation
```javascript
function openDryRunTest() {
    const entityType = currentPair.entityType;
    const targetSchema = currentPair.targetSchemaSubject;
    
    // Open modal with user search
    $('#testModal').modal('show');
    // Pre-fill target schema
    $('#testSchemaSelect').val(targetSchema);
}
```

### 4. Target Field CRUD for Kafka Schema
**Problem**: Cannot add new target fields because they don't exist in Kafka schema

**Solution**: Add schema field management with confirmation workflow

#### A. Architecture

```
User Action Flow:
1. User enters new target field name
2. System checks if field exists in Kafka schema
3. If NOT exists:
   a. Show confirmation modal
   b. Display field details to be created
   c. Ask for field type, description, required/optional
4. User confirms
5. System creates field in Kafka Schema Registry
6. System creates field mapping
```

#### B. New Components Needed

**1. Schema Field Manager Service**
```csharp
public interface ISchemaFieldManager
{
    Task<bool> FieldExistsAsync(string schemaSubject, string fieldName);
    Task<SchemaFieldInfo> GetFieldInfoAsync(string schemaSubject, string fieldName);
    Task<SchemaFieldInfo> AddFieldToSchemaAsync(string schemaSubject, SchemaFieldAddRequest request);
    Task<List<SchemaFieldInfo>> GetAllFieldsAsync(string schemaSubject);
}

public class SchemaFieldAddRequest
{
    public string FieldName { get; set; }
    public string FieldType { get; set; } // string, int, bool, etc.
    public bool IsRequired { get; set; }
    public string? Description { get; set; }
    public object? DefaultValue { get; set; }
}
```

**2. Schema Registry Client Enhancement**
```csharp
// Extend existing SchemaRegistryService
public async Task<int> RegisterSchemaVersionAsync(string subject, string schemaJson)
{
    // POST to /subjects/{subject}/versions
    // Returns new schema version ID
}

public async Task<string> GetLatestSchemaAsync(string subject)
{
    // GET /subjects/{subject}/versions/latest
}

public async Task<string> UpdateSchemaWithNewFieldAsync(string subject, SchemaFieldAddRequest field)
{
    // 1. Get current schema
    // 2. Parse Avro schema JSON
    // 3. Add new field to schema
    // 4. Register new schema version
    // 5. Return new schema JSON
}
```

**3. UI Components**

**Target Field Selection Enhancement**:
```html
<div class="input-group">
    <select id="targetFieldSelect" class="form-select">
        <!-- Existing fields -->
    </select>
    <button class="btn btn-outline-primary" onclick="addNewTargetField()">
        <i class="bi bi-plus-circle"></i> New Field
    </button>
</div>
```

**New Field Confirmation Modal**:
```html
<div class="modal" id="newFieldModal">
    <div class="modal-dialog">
        <div class="modal-content">
            <div class="modal-header bg-warning">
                <h5>Add New Target Field to Schema</h5>
            </div>
            <div class="modal-body">
                <div class="alert alert-info">
                    <i class="bi bi-info-circle"></i>
                    This field doesn't exist in the target schema.
                    It will be added as a new field.
                </div>
                
                <form id="newFieldForm">
                    <div class="mb-3">
                        <label class="form-label">Field Name *</label>
                        <input type="text" class="form-control" id="newFieldName" readonly>
                    </div>
                    
                    <div class="mb-3">
                        <label class="form-label">Field Type *</label>
                        <select class="form-select" id="newFieldType">
                            <option value="string">String</option>
                            <option value="int">Integer</option>
                            <option value="long">Long</option>
                            <option value="float">Float</option>
                            <option value="double">Double</option>
                            <option value="boolean">Boolean</option>
                            <option value="array">Array</option>
                            <option value="object">Object</option>
                        </select>
                    </div>
                    
                    <div class="mb-3">
                        <label class="form-label">Description</label>
                        <textarea class="form-control" id="newFieldDescription" rows="2"></textarea>
                    </div>
                    
                    <div class="mb-3 form-check">
                        <input type="checkbox" class="form-check-input" id="newFieldRequired">
                        <label class="form-check-label">Required Field</label>
                    </div>
                    
                    <div class="mb-3">
                        <label class="form-label">Default Value (if optional)</label>
                        <input type="text" class="form-control" id="newFieldDefault">
                    </div>
                </form>
                
                <div class="alert alert-warning">
                    <strong>Warning:</strong> This will create a new field in the Kafka schema.
                    Ensure downstream consumers can handle this field.
                </div>
            </div>
            <div class="modal-footer">
                <button class="btn btn-secondary" data-bs-dismiss="modal">Cancel</button>
                <button class="btn btn-success" onclick="confirmAddField()">
                    <i class="bi bi-check-circle"></i> Add Field & Create Mapping
                </button>
            </div>
        </div>
    </div>
</div>
```

#### C. API Endpoints

**1. Check if field exists**
```
GET /api/schema-registry/subjects/{subject}/fields/{fieldName}/exists
Response: { "exists": true|false }
```

**2. Add new field to schema**
```
POST /api/schema-registry/subjects/{subject}/fields
Body: {
  "fieldName": "newField",
  "fieldType": "string",
  "isRequired": false,
  "description": "Description",
  "defaultValue": null
}
Response: {
  "success": true,
  "schemaVersion": 2,
  "field": { ... }
}
```

**3. Get schema fields**
```
GET /api/schema-registry/subjects/{subject}/fields
Response: [ { fieldName, fieldType, isRequired, ... } ]
```

#### D. Implementation Steps

1. **Phase 1: Schema Field Manager Service** (2-3 hours)
   - Create `ISchemaFieldManager` interface
   - Implement schema reading/updating logic
   - Add Avro schema manipulation utilities

2. **Phase 2: API Endpoints** (1-2 hours)
   - Add schema field endpoints to `SchemaRegistryController`
   - Add validation and error handling

3. **Phase 3: UI Integration** (2-3 hours)
   - Add "New Field" button
   - Create confirmation modal
   - Wire up JavaScript handlers
   - Update field mapping save flow

4. **Phase 4: Testing** (1-2 hours)
   - Test field creation
   - Test mapping creation with new fields
   - Test error scenarios

#### E. Edge Cases to Handle

1. **Field name conflicts**: Check case-insensitive duplicates
2. **Schema compatibility**: Ensure new schema is backward compatible
3. **Type mismatches**: Validate field types
4. **Required fields**: Cannot add required fields to existing schema (breaks compatibility)
5. **Default values**: Ensure default value matches field type

## Implementation Priority

1. **High Priority**: Sync History Fix (30 min)
2. **High Priority**: Dry Run Test Button (2 hours)
3. **Medium Priority**: Target Field CRUD (8-10 hours)
4. **Low Priority**: SeedDataset cleanup (optional, only if perf testing not needed)

## Risk Assessment

### Sync History Fix
- **Risk**: Low
- **Impact**: High (visibility into system operations)
- **Effort**: Low

### Dry Run Test Button
- **Risk**: Low
- **Impact**: High (improved UX for testing)
- **Effort**: Medium

### Target Field CRUD
- **Risk**: Medium-High (schema changes can break consumers)
- **Impact**: High (enables full self-service field management)
- **Effort**: High
- **Mitigation**: 
  - Add schema version tracking
  - Require explicit confirmation
  - Log all schema changes
  - Add schema rollback capability

## Next Steps

**Please confirm:**
1. Should we keep SeedDataset/Performance Testing features?
2. Prefer modal or separate page for dry run test?
3. Approve target field CRUD approach?
4. Any additional requirements or concerns?

Once confirmed, I can proceed with implementation in the agreed priority order.
