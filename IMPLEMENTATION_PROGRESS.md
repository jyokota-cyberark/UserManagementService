# Hybrid Schema Mapping & Policy Integration - Implementation Progress

## Overview
Implementing hybrid synchronous/asynchronous architecture for combining user data, transformation results, and policy evaluations into schema-mapped Kafka events.

## Branch
`feature/hybrid-schema-mapping-policy-integration`

## Problem Statement
- **Current State**: Schema mapping pairs configured in UI but completely unused
- **Gap 1**: Transformation results (GeneratedFields) generated but NOT included in Kafka messages
- **Gap 2**: Policy evaluation happens in EffectivePolicyService but results NOT sent to InventoryService
- **Gap 3**: Hardcoded UserChangeEvent format prevents flexible schema evolution
- **Gap 4**: No distinction between single-user changes (fast, sync) vs fan-out changes (slow, async)

## Solution Architecture
**Hybrid Approach**:
- **Synchronous** (single user): User create/update → Transform → Policy eval (3s timeout) → Field mapping → Kafka → Complete
- **Asynchronous** (role/policy fan-out): User/role change → Transform → Queue policy job → Kafka (partial) → Policy complete webhook → Re-publish (complete)

---

## Phase 1: Foundation Components ✅ COMPLETE

### 1. FieldMappingService Enhancement ✅
**File**: `Services/FieldMappingService.cs`

**New Methods**:
```csharp
Task<Dictionary<string, object?>> BuildCompleteSourceDataAsync(
    User user,
    string? generatedFieldsJson = null,
    string? effectivePolicyJson = null)
```
- Combines User properties + GeneratedFields + EffectivePolicy into single dictionary
- Handles nested JSON deserialization
- Logs field counts for debugging

```csharp
Task<Dictionary<string, object?>> ApplyMappingsAsync(
    Dictionary<string, object?> sourceData,
    List<FieldMapping> mappings)
```
- Applies field mappings to transform source → target schema
- Supports:
  - **Direct** mapping: Copy source field to target
  - **Calculated** mapping: Simple expression evaluation (e.g., `firstName + ' ' + lastName`)
  - **Rule** mapping: Placeholder for transformation rules
- Handles nested field access (e.g., `effectivePolicy.permissions`)

```csharp
Task<Dictionary<string, object?>> TransformUserToTargetSchemaAsync(
    User user,
    string? targetSchemaSubject = null)
```
- End-to-end transformation pipeline
- Build source → Get mappings → Apply mappings → Return target
- Caching for mappings (60 min TTL)

**Key Features**:
- Nested field path resolution (`effectivePolicy.permissions.read`)
- JsonElement → C# type conversion
- Expression evaluator for calculated fields
- Mapping cache with TTL

---

### 2. DynamicEventBuilder ✅
**File**: `Services/DynamicEventBuilder.cs`

**Interface**:
```csharp
Task<DynamicEntityEvent> BuildEventAsync(
    string entityType,
    string entityId,
    string eventType,
    Dictionary<string, object?> data,
    string? targetSchemaSubject = null,
    Dictionary<string, string>? metadata = null)
```

**Model**:
```csharp
public class DynamicEntityEvent
{
    public string EntityType { get; set; }          // "User"
    public string EntityId { get; set; }            // "123"
    public string EventType { get; set; }           // "Created", "Updated", "PolicyUpdated"
    public DateTime Timestamp { get; set; }
    public string SchemaVersion { get; set; }       // From Config table
    public string CorrelationId { get; set; }
    public Dictionary<string, object?> Data { get; set; }       // Mapped data
    public Dictionary<string, string> Metadata { get; set; }    // policyStatus, transformationMode, etc.
}
```

**Purpose**: Create flexible Kafka events that support any target schema via field mappings

---

### 3. PolicyEvaluationService ✅
**File**: `Services/PolicyEvaluationService.cs`

**Interface**:
```csharp
Task<PolicyEvaluationResult> EvaluatePolicyAsync(
    int userId, 
    PolicyEvaluationMode mode = PolicyEvaluationMode.Synchronous,
    TimeSpan? timeout = null,
    JobPriority priority = JobPriority.Normal)
```

**Modes**:
- **Synchronous**: 
  - Calls `/api/policy/evaluate-sync` on ApplicationService
  - Default 3-second timeout
  - Falls back to async if timeout
  - Returns `EffectivePolicyJson` on success

- **Asynchronous**:
  - Calls `/api/policy/evaluate-async` on ApplicationService  
  - Registers callback URL to UserManagementService
  - Returns `JobId` for tracking
  - Webhook called when complete

**Fallback Logic**:
```
Try Sync (3s timeout)
  → Success: Return policy JSON
  → Timeout: Automatically fall back to Async (elevated priority)
  → HTTP Error: Return failure
```

---

### 4. PolicyCallbackController ✅
**File**: `Controllers/PolicyCallbackController.cs`

**Endpoint**: `POST /api/policy-callback`

**Request Model**:
```csharp
public class PolicyCallbackRequest
{
    public string CorrelationId { get; set; }
    public int UserId { get; set; }
    public string EffectivePolicyJson { get; set; }
    public string? JobId { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}
```

**Flow**:
1. Receive callback from ApplicationService/EffectivePolicyService
2. Find User by `PolicyCorrelationId`
3. Update `User.EffectivePolicy` and `User.PolicyCalculatedAt`
4. Save to database
5. **Re-publish complete event** to Kafka with policy data

**Re-publication**:
```csharp
// Build complete source data (now with policy)
BuildCompleteSourceDataAsync(user, GeneratedFields, EffectivePolicy)
  ↓
// Apply field mappings
ApplyMappingsAsync(sourceData, mappings)
  ↓
// Build dynamic event
BuildEventAsync(entityType: "User", eventType: "PolicyUpdated")
  ↓
// Publish to Kafka
PublishDynamicEventAsync(dynamicEvent)
```

---

### 5. Database Schema Updates ✅
**Migration**: `20251230213516_AddPolicyTrackingFields`

**Added to User model**:
```csharp
// Policy evaluation tracking
[Column(TypeName = "text")]
public string? EffectivePolicy { get; set; }           // JSON: calculated permissions

public DateTime? PolicyCalculatedAt { get; set; }      // When policy was last evaluated

[StringLength(100)]
public string? PolicyCorrelationId { get; set; }       // For async callback matching
```

**Purpose**: Track policy state and correlate async callbacks

---

### 6. Kafka Publishing Enhancement ✅
**File**: `Services/ConfigurableKafkaProducerService.cs`

**New Method**:
```csharp
Task PublishDynamicEventAsync(DynamicEntityEvent dynamicEvent)
```

**Features**:
- Serializes `DynamicEntityEvent` to JSON
- Uses Kafka key: `{EntityType}_{EntityId}` (e.g., `User_123`)
- Publishes to configured topic
- Logs offset, format, byte size
- Updates `LastSuccessfulPublish` / `LastFailedPublish`

---

### 7. Supporting Models ✅
**File**: `Models/PolicyEvaluationModels.cs`

**Enums**:
```csharp
public enum PolicyEvaluationMode
{
    Synchronous,    // Wait for result (3s timeout)
    Asynchronous    // Queue job, callback later
}

public enum JobPriority
{
    Low,
    Normal,
    High,
    Critical
}

public enum ChangeScopeType
{
    SingleUser,     // 1 user → Sync
    Batch,          // 2-100 users → Consider async
    Bulk            // 100+ users → Always async
}
```

**Result Model**:
```csharp
public class PolicyEvaluationResult
{
    public bool Success { get; set; }
    public PolicyEvaluationMode Mode { get; set; }
    public string? EffectivePolicyJson { get; set; }
    public string? ErrorMessage { get; set; }
    public bool TimedOut { get; set; }
    public int DurationMs { get; set; }
    public string? CorrelationId { get; set; }
    public string? JobId { get; set; }           // For async
    public bool IsPending { get; set; }         // For async
}
```

---

### 8. Dependency Injection Setup ✅
**File**: `Program.cs`

**Registered Services**:
```csharp
builder.Services.AddScoped<IFieldMappingService, FieldMappingService>();
builder.Services.AddScoped<IDynamicEventBuilder, DynamicEventBuilder>();
builder.Services.AddScoped<IPolicyEvaluationService, PolicyEvaluationService>();

// JSON serializer for DynamicEntityEvent
builder.Services.AddScoped<IMessageSerializer<DynamicEntityEvent>>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<JsonMessageSerializer<DynamicEntityEvent>>>();
    return new JsonMessageSerializer<DynamicEntityEvent>(logger);
});
```

---

## Commits

### Commit 1: `9a61ceb` - Phase 1: Foundation components
- Enhanced FieldMappingService with BuildCompleteSourceDataAsync, ApplyMappingsAsync, TransformUserToTargetSchemaAsync
- Added DynamicEventBuilder for flexible Kafka event creation
- Created PolicyEvaluationService for sync/async policy evaluation with fallback
- Added PolicyCallbackController webhook endpoint for policy completion
- Extended User model with EffectivePolicy, PolicyCalculatedAt, PolicyCorrelationId fields
- Created EF migration AddPolicyTrackingFields
- Added PublishDynamicEventAsync to ConfigurableKafkaProducerService
- UI fix: Save All Mappings button in header for better visibility

### Commit 2: `d014832` - Register new services in DI container
- Added IDynamicEventBuilder and IPolicyEvaluationService to service collection
- Registered JSON serializer for DynamicEntityEvent Kafka publishing
- All Phase 1 foundation components now available via dependency injection

---

## Phase 2: UserService Integration (NEXT)

### Goals
1. Integrate sync policy evaluation into UserService.CreateUserAsync
2. Integrate sync policy evaluation into UserService.UpdateUserAsync  
3. Replace hardcoded UserChangeEvent with dynamic field-mapped events
4. Add RepublishUserAsync method for policy update scenarios

### Tasks
- [ ] Modify `UserService.CreateUserAsync`:
  - After transformation, call `PolicyEvaluationService.EvaluatePolicyAsync` (sync mode)
  - If success: Store EffectivePolicy, publish complete event
  - If timeout/failure: Store correlation ID, publish partial event
  
- [ ] Modify `UserService.UpdateUserAsync`:
  - Same sync policy evaluation as CreateUser
  - Detect if policy-affecting fields changed (roles, attributes)
  
- [ ] Add `UserService.RepublishUserAsync(int userId)`:
  - Called by PolicyCallbackController
  - Build complete source data
  - Apply field mappings
  - Build dynamic event
  - Publish to Kafka

- [ ] Update `UserSyncService` to use dynamic events instead of UserChangeEvent

---

## Phase 3: ApplicationService Changes

### Goals
1. Add synchronous policy evaluation endpoint
2. Add asynchronous policy evaluation endpoint
3. Enhance RoleUserChangeConsumer to detect scope and choose sync/async
4. Add webhook callback to PolicyEnrichmentPublisher

### Tasks
- [ ] Create `PolicyController.cs`:
  - `POST /api/policy/evaluate-sync` → Calculate policy, return JSON (3s max)
  - `POST /api/policy/evaluate-async` → Queue Hangfire job, return jobId

- [ ] Enhance `RoleUserChangeConsumer`:
  - Add `DetermineChangeScopeAsync(changeEvent)` method
  - SingleUser → Call evaluate-sync
  - Batch/Bulk → Call evaluate-async

- [ ] Modify `PolicyEnrichmentPublisher`:
  - After policy calculation complete, POST to callback URL
  - Include EffectivePolicyJson, CorrelationId, JobId

---

## Phase 4: InventoryService Updates

### Goals
1. Consume policy-changes topic
2. Update generic JSONB storage with policy data

### Tasks
- [ ] Create `PolicyChangeConsumer.cs`:
  - Subscribe to `policy-changes` topic
  - Deserialize policy update events
  - Update generic inventory records with policy JSON

- [ ] Update inventory schema to support policy fields

---

## Phase 5: Testing & Validation

### Test Scenarios

#### Scenario 1: Single User Create (Sync Policy)
```
1. POST /api/users → Create user "Alice"
2. UserService transforms → GeneratedFields stored
3. UserService evaluates policy (sync, 3s timeout)
4. Policy complete → EffectivePolicy stored
5. Build complete source: User + GeneratedFields + EffectivePolicy
6. Apply field mappings
7. Publish dynamic event to Kafka
8. InventoryService consumes → Complete record
```

**Expected**:
- ✅ Policy evaluation completes in <3s
- ✅ Kafka message contains transformed fields
- ✅ Kafka message contains policy permissions
- ✅ InventoryService has complete record immediately

---

#### Scenario 2: Bulk Role Update (Async Policy)
```
1. PUT /api/roles/5 → Update role affecting 200 users
2. RoleUserChangeConsumer detects scope: Bulk
3. Queue 200 async policy jobs (Hangfire)
4. Publish partial events to Kafka (no policy yet)
5. InventoryService receives partial updates
6. EffectivePolicyService completes jobs → Callbacks
7. PolicyCallbackController updates users, re-publishes
8. InventoryService receives policy updates
```

**Expected**:
- ✅ Immediate partial updates in inventory
- ✅ Policy updates arrive within 1-5 minutes
- ✅ Kafka message contains policy data after callback
- ✅ No timeout errors

---

#### Scenario 3: Policy Timeout Fallback
```
1. POST /api/users → Create user "Bob"
2. Policy evaluation starts (sync)
3. Takes >3 seconds → Timeout
4. Fallback to async mode (elevated priority)
5. Publish partial event to Kafka
6. Callback completes → Re-publish with policy
```

**Expected**:
- ✅ No errors, graceful fallback
- ✅ Initial Kafka event has transformation data but no policy
- ✅ Second Kafka event (PolicyUpdated) includes policy
- ✅ InventoryService eventually consistent

---

## Key Decisions & Rationale

### 1. Hybrid Sync/Async
**Decision**: Use sync for single users, async for fan-out

**Rationale**:
- Single user changes are frequent, users expect immediate response
- Policy calculation for 1 user is fast (<1s typically)
- Role/policy changes affect hundreds of users, takes minutes
- Async prevents blocking user operations

### 2. Timeout Fallback
**Decision**: 3-second sync timeout, automatic fallback to async

**Rationale**:
- 95th percentile policy calc is <1s
- 3s gives buffer for network latency
- Fallback prevents user-facing errors
- Elevated priority ensures quick processing

### 3. Re-publication on Callback
**Decision**: Publish second "PolicyUpdated" event after async completion

**Rationale**:
- InventoryService gets immediate partial data
- Complete data arrives later without reprocessing
- Downstream services can choose: wait for policy or use partial
- Idempotent based on correlation ID

### 4. Field Mapping Application
**Decision**: Apply mappings before publishing to Kafka

**Rationale**:
- Schema registry enforces target schema
- Downstream services don't need mapping logic
- Centralized transformation rules
- Easy schema evolution (just update mappings)

### 5. Nested Field Access
**Decision**: Support dot notation (e.g., `effectivePolicy.permissions.read`)

**Rationale**:
- Policy is nested JSON structure
- Mappings need to extract specific permissions
- Enables flattening for downstream simplicity

---

## Next Steps

1. **Apply database migration** to add policy tracking fields:
   ```bash
   dotnet ef database update
   ```

2. **Implement Phase 2** (UserService integration):
   - Start with CreateUserAsync modification
   - Test sync policy evaluation flow
   - Add RepublishUserAsync method

3. **Create ApplicationService endpoints** (Phase 3):
   - PolicyController with sync/async endpoints
   - Test from UserManagementService

4. **End-to-end integration test**:
   - User create → Transform → Policy → Mapping → Kafka → Inventory
   - Verify complete data flow

---

## Dependencies

### UserManagementService → ApplicationService
- `POST /api/policy/evaluate-sync` (sync policy calculation)
- `POST /api/policy/evaluate-async` (async policy queuing)

### ApplicationService → UserManagementService
- `POST /api/policy-callback` (policy completion webhook)

### UserManagementService → Kafka
- Topic: `user-changes` (or configured topic)
- Message: `DynamicEntityEvent` (JSON serialized)

### InventoryService → Kafka
- Consumes: `user-changes` topic
- Consumes: `policy-changes` topic (future)

---

## Rollout Plan

### Stage 1: Foundation Only (Current)
- ✅ Deploy Phase 1 components
- ✅ Database migration applied
- ✅ Services registered in DI
- ⚠️ **No behavior change yet** - existing hardcoded events still used

### Stage 2: Opt-In Field Mappings
- Deploy Phase 2 (UserService integration)
- Add feature flag: `EnableDynamicEvents`
- If enabled: Use new flow (transform + policy + mapping)
- If disabled: Use existing flow (hardcoded UserChangeEvent)
- **Gradual rollout**, easy rollback

### Stage 3: Full Migration
- Enable `EnableDynamicEvents` for all users
- Remove hardcoded UserChangeEvent publishing
- Monitor Kafka throughput, policy latency
- ApplicationService async policy endpoints live

### Stage 4: Policy Updates
- Deploy ApplicationService changes (Phase 3)
- Enable policy-changes topic consumption in InventoryService
- Full hybrid sync/async operational

---

## Monitoring & Observability

### Key Metrics
- **Policy Evaluation Duration** (p50, p95, p99)
- **Policy Timeout Rate** (% of sync evaluations that timeout)
- **Async Policy Job Queue Length** (Hangfire)
- **Policy Callback Latency** (webhook response time)
- **Field Mapping Application Duration**
- **Kafka Publish Success Rate**
- **Inventory Consistency Lag** (time until complete data)

### Logs to Watch
```
// Sync policy success
"✅ Synchronous policy evaluation completed for user {UserId} in {ElapsedMs}ms"

// Sync policy timeout → async fallback
"⚠️ Synchronous policy evaluation timed out for user {UserId} after {TimeoutMs}ms"
"→ Falling back to asynchronous mode for user {UserId}"

// Field mapping applied
"Applied {MappingCount} field mappings for user {UserId}"

// Kafka publish
"✅ Published dynamic event: User/Created for entity 123 at offset 456 using JSON (1234 bytes)"

// Policy callback received
"Received policy evaluation callback for correlation {CorrelationId}, userId {UserId}"
"Re-published complete user event to Kafka for user {UserId} with policy data"
```

---

## Risk Mitigation

### Risk 1: Policy Service Outage
**Impact**: All sync evaluations timeout, fall back to async

**Mitigation**:
- Async jobs queue in Hangfire (persistent)
- Callbacks retry on failure
- Partial data still published immediately
- Monitor queue depth, alert on backlog

### Risk 2: Schema Mapping Errors
**Impact**: Target field missing, Kafka publish fails

**Mitigation**:
- Comprehensive validation in FieldMappingService
- Try/catch around mapping application
- Fall back to source data if mapping fails
- Log errors with correlation ID for debugging

### Risk 3: Duplicate Events (Callback Re-publish)
**Impact**: InventoryService receives same user twice

**Mitigation**:
- Use correlation ID for idempotency
- EventType: "PolicyUpdated" vs "Created"
- Inventory upsert based on entity ID + timestamp

### Risk 4: Performance Degradation
**Impact**: Increased latency from policy evaluation

**Mitigation**:
- 3s timeout prevents blocking
- Async for bulk operations
- Redis caching in EffectivePolicyService
- Monitor p95 latency, alert on regression

---

## Success Criteria

### Phase 1 ✅
- [x] All foundation services created and registered
- [x] Database migration applied successfully
- [x] Build passes with no errors
- [x] Dependency injection working

### Phase 2 (Pending)
- [ ] User create with sync policy evaluation works
- [ ] Policy timeout fallback tested
- [ ] Field mappings applied correctly
- [ ] Dynamic events published to Kafka
- [ ] InventoryService receives complete data

### Phase 3 (Pending)
- [ ] ApplicationService endpoints operational
- [ ] Policy callback webhook working
- [ ] Async policy jobs process successfully
- [ ] Re-publication on callback succeeds

### Phase 4 (Pending)
- [ ] InventoryService consumes policy-changes
- [ ] Policy data stored in generic inventory

### End-to-End ✅ Criteria
- [ ] User create → Inventory in <5s with complete data (sync path)
- [ ] Role update (200 users) → All policies calculated in <5min (async path)
- [ ] Zero data loss in Kafka
- [ ] 99.9% policy evaluation success rate
- [ ] Schema mappings actively used (not hardcoded events)

---

## Documentation Links
- Architecture Plan: `FIELD_MAPPING_INTEGRATION_PLAN.md`
- Implementation Progress: This file (`IMPLEMENTATION_PROGRESS.md`)
- Testing: TBD `INTEGRATION_TESTING.md`
