# Field Mapping Integration Plan
**Combining Transformation Results with Schema Mappings for Kafka**

## Problem Statement

Currently, the system has two disconnected paths:
1. **Transformation Pipeline**: Generates effective policies and stores them in `GeneratedFields`
2. **Kafka Publishing**: Uses hardcoded `UserChangeEvent` that doesn't include transformation results

The schema mapping pairs are configured but not used. We need to properly combine:
- Base entity data (User properties)
- Transformation results (EffectivePolicy, GeneratedFields)
- Schema mapping configuration (field mappings to Kafka schema)

## Architecture Overview

### Data Flow

```
┌──────────────────────────────────────────────────────────────────────┐
│ 1. Entity CRUD Operation (Create/Update/Delete User)                 │
└──────────────────────────┬───────────────────────────────────────────┘
                           ↓
┌──────────────────────────────────────────────────────────────────────┐
│ 2. Apply Transformations (via IntegratedTransformationService)       │
│    Input:  User (raw data)                                           │
│    Output: TransformedData + GeneratedFields (effective policy)      │
│    Store:  In User.TransformedData, User.GeneratedFields             │
└──────────────────────────┬───────────────────────────────────────────┘
                           ↓
┌──────────────────────────────────────────────────────────────────────┐
│ 3. Build Source Data (NEW - FieldMappingService)                     │
│    Combine: User entity + GeneratedFields → Unified source object    │
│    Example:                                                           │
│    {                                                                  │
│      "firstName": "John",                                             │
│      "lastName": "Doe",                                               │
│      "department": "Engineering",                                     │
│      "effectivePolicy": {                                             │
│        "permissions": ["read", "write"],                              │
│        "roles": ["Developer", "TeamLead"],                            │
│        "calculatedAccess": "Full"                                     │
│      }                                                                │
│    }                                                                  │
└──────────────────────────┬───────────────────────────────────────────┘
                           ↓
┌──────────────────────────────────────────────────────────────────────┐
│ 4. Apply Field Mappings (NEW - FieldMappingService)                  │
│    Retrieve: Field mappings for "User" entity type                   │
│    Apply:    Source field → Target field transformations             │
│              - Direct: Copy value as-is                               │
│              - Rule: Apply transformation rule                        │
│              - Calculated: Evaluate expression                        │
└──────────────────────────┬───────────────────────────────────────────┘
                           ↓
┌──────────────────────────────────────────────────────────────────────┐
│ 5. Build Dynamic Kafka Event (NEW - DynamicEventBuilder)             │
│    Output: JSON message matching target Kafka schema                 │
│    Example:                                                           │
│    {                                                                  │
│      "user_id": 123,                                                  │
│      "full_name": "John Doe",          // Calculated from mappings   │
│      "dept_code": "ENG",               // Mapped from department      │
│      "access_level": "Full",           // From effectivePolicy        │
│      "permissions": ["read", "write"], // From effectivePolicy        │
│      "event_type": "Created",                                         │
│      "timestamp": "2025-12-30T..."                                    │
│    }                                                                  │
└──────────────────────────┬───────────────────────────────────────────┘
                           ↓
┌──────────────────────────────────────────────────────────────────────┐
│ 6. Publish to Kafka (ConfigurableKafkaProducerService)               │
│    Serialize: Using configured format (JSON/Avro)                    │
│    Validate: Against schema registry (if enabled)                    │
│    Publish:  To configured topic                                     │
└──────────────────────────────────────────────────────────────────────┘
```

## Implementation Components

### Component 1: FieldMappingService

**File**: `Services/FieldMappingService.cs`

**Purpose**: Apply field mappings from local schema to target schema

**Key Methods**:
```csharp
public interface IFieldMappingService
{
    /// <summary>
    /// Get all field mappings for an entity type and target schema
    /// </summary>
    Task<List<FieldMapping>> GetMappingsForEntityAsync(
        string entityType, 
        string? targetSchemaSubject = null);
    
    /// <summary>
    /// Build combined source data (entity + generated fields)
    /// </summary>
    Task<Dictionary<string, object?>> BuildSourceDataAsync(
        object entity, 
        string? generatedFieldsJson);
    
    /// <summary>
    /// Apply field mappings to source data to produce target data
    /// </summary>
    Task<Dictionary<string, object?>> ApplyMappingsAsync(
        Dictionary<string, object?> sourceData,
        List<FieldMapping> mappings);
    
    /// <summary>
    /// Complete transformation: source → apply mappings → target
    /// </summary>
    Task<Dictionary<string, object?>> TransformToTargetSchemaAsync(
        string entityType,
        object entity,
        string? generatedFieldsJson,
        string? targetSchemaSubject = null);
}
```

**Implementation Details**:
1. Deserialize entity to dictionary
2. Deserialize GeneratedFields JSON and merge
3. For each mapping:
   - **Direct**: Copy `sourceData[sourceField]` to `targetData[targetField]`
   - **Rule**: Look up transformation rule and apply
   - **Calculated**: Evaluate expression against sourceData
4. Return dictionary with target field names

### Component 2: DynamicEventBuilder

**File**: `Services/DynamicEventBuilder.cs`

**Purpose**: Build dynamic Kafka events with proper metadata

**Key Methods**:
```csharp
public interface IDynamicEventBuilder
{
    /// <summary>
    /// Build a dynamic event for Kafka publishing
    /// </summary>
    Task<DynamicEntityEvent> BuildEventAsync(
        string entityType,
        string operation,
        Dictionary<string, object?> targetData,
        object originalEntity);
}

public class DynamicEntityEvent
{
    public string EntityType { get; set; }
    public string Operation { get; set; }  // Created, Updated, Deleted
    public DateTime Timestamp { get; set; }
    public string SchemaVersion { get; set; }
    public Dictionary<string, object?> Data { get; set; }  // Mapped fields
    public Dictionary<string, object?> Metadata { get; set; }  // Additional info
}
```

### Component 3: Enhanced UserSyncService

**File**: `Services/UserSyncService.cs` (modify existing)

**Changes**:
```csharp
public async Task<bool> SyncUserChangeAsync(
    User user, 
    string operation,
    string? generatedFields = null)  // NEW parameter
{
    // Build target data using field mappings
    var targetData = await _fieldMappingService.TransformToTargetSchemaAsync(
        entityType: "User",
        entity: user,
        generatedFieldsJson: generatedFields,
        targetSchemaSubject: null  // Use default schema pair
    );
    
    // Build dynamic event
    var dynamicEvent = await _dynamicEventBuilder.BuildEventAsync(
        entityType: "User",
        operation: operation,
        targetData: targetData,
        originalEntity: user
    );
    
    // Publish using configured strategy
    switch (syncStrategy.ToLower())
    {
        case "kafka":
            return await SyncViaKafkaAsync(dynamicEvent);
        // ... other strategies
    }
}
```

### Component 4: Enhanced ConfigurableKafkaProducerService

**File**: `Services/ConfigurableKafkaProducerService.cs` (modify existing)

**Changes**:
```csharp
public async Task PublishDynamicEventAsync(DynamicEntityEvent dynamicEvent)
{
    // Serialize the dynamic event data
    var eventJson = JsonSerializer.Serialize(new
    {
        entityType = dynamicEvent.EntityType,
        operation = dynamicEvent.Operation,
        timestamp = dynamicEvent.Timestamp,
        schemaVersion = dynamicEvent.SchemaVersion,
        data = dynamicEvent.Data,  // Contains mapped fields + effective policy
        metadata = dynamicEvent.Metadata
    });
    
    // Serialize using configured format (JSON/Avro)
    var valueBytes = await _serializer.SerializeAsync(eventJson, $"{_topic}-value");
    
    // Publish to Kafka
    var message = new Message<string, byte[]>
    {
        Key = ExtractKey(dynamicEvent),
        Value = valueBytes,
        Headers = BuildHeaders(dynamicEvent)
    };
    
    await _producer.ProduceAsync(_topic, message);
}
```

### Component 5: Updated UserService

**File**: `Services/UserService.cs` (modify existing)

**Changes**:
```csharp
public async Task<User> CreateUserAsync(User user)
{
    user.CreatedDate = DateTime.UtcNow;
    user.UpdatedDate = DateTime.UtcNow;

    // Apply transformation
    await ApplyTransformationAsync(user, isNew: true);

    // Save to database
    _context.Users.Add(user);
    await _context.SaveChangesAsync();

    _logger.LogInformation("User {UserId} created successfully", user.Id);

    // Sync user change WITH generated fields
    await _userSyncService.SyncUserChangeAsync(
        user: user,
        operation: "Created",
        generatedFields: user.GeneratedFields  // INCLUDE transformation results
    );

    return user;
}
```

## Configuration Schema

### Field Mapping Example

For a User entity with transformation results:

```json
{
  "entityType": "User",
  "targetSchemaSubject": "inventory-user-changes",
  "mappings": [
    {
      "sourceField": "Id",
      "targetField": "user_id",
      "mappingType": "direct"
    },
    {
      "sourceField": null,
      "targetField": "full_name",
      "mappingType": "calculated",
      "expression": "firstName + ' ' + lastName"
    },
    {
      "sourceField": "Department",
      "targetField": "dept_code",
      "mappingType": "rule",
      "transformationRuleId": 123
    },
    {
      "sourceField": "effectivePolicy.calculatedAccess",
      "targetField": "access_level",
      "mappingType": "direct"
    },
    {
      "sourceField": "effectivePolicy.permissions",
      "targetField": "permissions",
      "mappingType": "direct"
    },
    {
      "sourceField": "effectivePolicy.roles",
      "targetField": "roles",
      "mappingType": "direct"
    }
  ]
}
```

### Source Data Structure (Combined)

```json
{
  "Id": 123,
  "firstName": "John",
  "lastName": "Doe",
  "email": "john.doe@example.com",
  "department": "Engineering",
  "jobTitle": "Senior Developer",
  "isActive": true,
  "effectivePolicy": {
    "permissions": ["read", "write", "delete"],
    "roles": ["Developer", "TeamLead"],
    "calculatedAccess": "Full",
    "restrictedResources": [],
    "policyVersion": "v1.2",
    "evaluatedAt": "2025-12-30T12:00:00Z"
  }
}
```

### Target Kafka Message (After Mapping)

```json
{
  "entityType": "User",
  "operation": "Created",
  "timestamp": "2025-12-30T12:00:00Z",
  "schemaVersion": "User-v2",
  "data": {
    "user_id": 123,
    "full_name": "John Doe",
    "dept_code": "ENG",
    "access_level": "Full",
    "permissions": ["read", "write", "delete"],
    "roles": ["Developer", "TeamLead"],
    "policy_version": "v1.2"
  },
  "metadata": {
    "source": "user-management-service",
    "correlationId": "abc-123-xyz"
  }
}
```

## Implementation Phases

### Phase 1: Foundation (Day 1-2)
- [ ] Create `IFieldMappingService` interface
- [ ] Implement `FieldMappingService` with basic field mapping logic
- [ ] Add unit tests for field mapping service
- [ ] Create `IDynamicEventBuilder` interface
- [ ] Implement `DynamicEventBuilder`

### Phase 2: Integration (Day 3-4)
- [ ] Modify `UserSyncService` to use field mapping service
- [ ] Update `UserService.CreateUserAsync` to pass GeneratedFields
- [ ] Update `UserService.UpdateUserAsync` to pass GeneratedFields
- [ ] Create migration for any schema changes needed

### Phase 3: Kafka Publishing (Day 4-5)
- [ ] Add `PublishDynamicEventAsync` to `ConfigurableKafkaProducerService`
- [ ] Update serialization to handle dynamic events
- [ ] Add validation against schema registry
- [ ] Update outbox publisher to handle dynamic events

### Phase 4: Testing & Validation (Day 5-6)
- [ ] Create integration tests for full flow
- [ ] Test with real Kafka instance
- [ ] Validate messages in inventory service
- [ ] Test schema validation
- [ ] Performance testing

### Phase 5: UI & Monitoring (Day 6-7)
- [ ] Update field mapping UI to show mapping preview
- [ ] Add monitoring for mapping failures
- [ ] Add logging for transformation → mapping flow
- [ ] Create dashboard for mapping metrics

## Success Criteria

1. ✅ Transformation results (effective policy) are included in Kafka messages
2. ✅ Field mappings are applied when publishing to Kafka
3. ✅ Local schema = Base Entity + Generated Fields
4. ✅ Kafka schema matches configured target schema
5. ✅ No breaking changes to existing API contracts
6. ✅ Backward compatible with existing consumers
7. ✅ All tests passing
8. ✅ Documentation updated

## Migration Strategy

### Backward Compatibility

1. **Dual Publishing (Optional)**:
   - Publish both old format (UserChangeEvent) and new format (DynamicEntityEvent)
   - Allow consumers to migrate gradually
   - Deprecate old format after migration period

2. **Feature Flag**:
   - Add config: `Kafka:UseDynamicEvents` (default: false)
   - Gradually enable per entity type
   - Monitor for issues before full rollout

3. **Schema Versioning**:
   - Use schema version in messages
   - Consumers can handle multiple versions
   - Add v2 handler in inventory service

## Open Questions

1. **Nested Field Access**: How to handle deep nested fields like `effectivePolicy.roles`?
   - Use JSON path notation (e.g., `$.effectivePolicy.roles`)
   - Implement JSON path evaluator

2. **Array Transformations**: How to map arrays/lists?
   - Support array mapping (1:1, 1:many, many:1)
   - Add array transformation rules

3. **Schema Registry Integration**: Should we auto-register schemas?
   - Yes, based on field mappings
   - Generate Avro schemas from mapping configuration

4. **Performance**: Impact on high-volume operations?
   - Cache field mappings by entity type
   - Optimize JSON serialization/deserialization
   - Consider async processing for heavy transformations

5. **Error Handling**: What if mapping fails?
   - Fallback to direct mapping
   - Log error and publish original data
   - Add to dead letter queue for review

## Next Steps

1. **Review this plan** with the team
2. **Prioritize features** - What's MVP vs nice-to-have?
3. **Create Jira tickets** for each component
4. **Estimate effort** for each phase
5. **Begin implementation** with Phase 1

## Related Documentation

- [AUTHENTICATION_FIX_SUMMARY.md](./AUTHENTICATION_FIX_SUMMARY.md)
- [INTEGRATION.md](../InventorySystem/INTEGRATION.md)
- [Field Mappings UI](./Pages/FieldMappings.cshtml)
- [Transformation Rules](./Pages/TransformationRules.cshtml)
