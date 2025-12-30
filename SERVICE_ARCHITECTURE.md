# UserManagementService Architecture

**Port:** 5003
**Database:** inventorypoc_users
**Technology:** ASP.NET Core 9.0, Entity Framework Core, PostgreSQL, Kafka, JWT, SignalR

User Management Service is the primary data producer for the Inventory System. It handles user CRUD operations, authentication/authorization, transformation pipeline integration, and event publishing to Kafka.

## Service Overview

```
┌─────────────────────────────────────────┐
│    USER MANAGEMENT SERVICE (5003)       │
├─────────────────────────────────────────┤
│  Controllers (18)                       │
│  ├─ Auth (JWT, Cookie, MFA)            │
│  ├─ Users (CRUD, search, sync)         │
│  ├─ Roles (RBAC)                       │
│  ├─ Permissions                         │
│  ├─ Field Mapping                       │
│  ├─ Transformation (Jobs, Rules)       │
│  └─ System utilities                    │
│                                         │
│  Services (20+)                        │
│  ├─ Authentication (JWT, Password)     │
│  ├─ Authorization (RBAC/ABAC)          │
│  ├─ Kafka Producers (hot-reload)       │
│  ├─ Transformation Pipeline             │
│  ├─ Schema Registry Integration        │
│  └─ SignalR Notifications              │
│                                         │
│  Database (15 tables)                  │
│  ├─ Users + Auth tokens                │
│  ├─ Roles + Permissions                │
│  └─ Transformation Config               │
└────────┬────────────────────────────────┘
         │
         ├─ Publishes: user-changes → Kafka
         ├─ Consumes: Via SyncHub (SignalR)
         └─ Integrates: Schema Registry, Transform Engine
```

## Controllers (18 Total)

### Authentication & User Management

**AuthController** (`/Controllers/AuthController.cs`)
- `POST /auth/register` - New user registration
- `POST /auth/login` - User login (returns JWT + cookie)
- `POST /auth/logout` - Logout (invalidate token)
- `POST /auth/refresh` - Refresh access token
- `POST /auth/validate-token` - Validate JWT
- `POST /auth/forgot-password` - Request password reset
- `POST /auth/reset-password` - Execute password reset
- `GET /auth/security-questions` - Get questions for MFA
- `POST /auth/verify-security-answers` - Verify MFA

**UsersApiController** (`/Controllers/UsersApiController.cs`)
- `GET /api/users` - List all users (paginated)
- `GET /api/users/{id}` - Get user by ID
- `POST /api/users` - Create user
- `PUT /api/users/{id}` - Update user
- `DELETE /api/users/{id}` - Delete user
- `GET /api/users/search` - Search by name/email/department
- `GET /api/users/count` - Total user count
- **Side effects:**
  - Auto-assigns AllUsers role on creation
  - Publishes to Kafka (user-changes topic)
  - Applies transformations before save
  - Logs to SyncHistory

**UsersController** (`/Controllers/UsersController.cs`)
- Razor Pages controller for web UI
- `/Users` - Users list page
- `/CreateUser` - Create form
- `/EditUser/{id}` - Edit form
- `/UserDetails/{id}` - Detail view

### Role & Permission Management

**RolesController** (`/Controllers/RolesController.cs`)
- `GET /api/roles` - List all roles
- `GET /api/roles/{id}` - Get role by ID
- `POST /api/roles` - Create role
- `PUT /api/roles/{id}` - Update role
- `DELETE /api/roles/{id}` - Delete role (checks dependencies)
- `POST /api/roles/{id}/users/{userId}` - Assign user to role
- `DELETE /api/roles/{id}/users/{userId}` - Remove user from role
- `POST /api/roles/{id}/permissions` - Bulk update role permissions
- **Protected System Roles:** Administrators, AllUsers (read-only)
- **Side effects:**
  - Triggers EffectivePolicyService recalculation
  - Publishes role-changes event
  - Validates no duplicate assignments

**PermissionsController** (`/Controllers/PermissionsController.cs`)
- `GET /api/permissions` - List all permissions
- `GET /api/permissions/categories` - Get permission categories
- `POST /api/permissions` - Create permission
- `PUT /api/permissions/{id}` - Update permission
- `DELETE /api/permissions/{id}` - Delete permission
- **Validation:** Prevents deletion if assigned to roles

### Field Mapping & Schema Management

**FieldMappingController** (`/Controllers/FieldMappingController.cs`)
- `GET /api/field-mappings` - List all mappings
- `GET /api/field-mappings/{entityType}` - Get mappings for entity type
- `GET /api/field-mappings/{entityType}/schema` - Get source schema
- `POST /api/field-mappings/auto-map` - Auto-map fields with matching names
- `POST /api/field-mappings` - Create custom mapping
- `PUT /api/field-mappings/{id}` - Update mapping
- `DELETE /api/field-mappings/{id}` - Delete mapping
- `POST /api/field-mappings/{entityType}/revert` - Reset to defaults
- **Mapping Types:** direct, rule-based, calculated
- **Features:**
  - Links source fields to target Kafka schema subjects
  - Supports multiple mapping strategies
  - Auto-discovery from entity types

**SchemaRegistryController** (`/Controllers/SchemaRegistryController.cs`)
- `GET /api/schema-registry/subjects` - List subjects in Schema Registry
- `GET /api/schema-registry/subjects/{subject}/versions/{version}` - Get specific schema
- `GET /api/schema-registry/subjects/{subject}/versions` - List schema versions
- `POST /api/schema-registry/register` - Register new schema
- `POST /api/schema-registry/validate` - Validate data against schema
- **Integration:** Confluent Schema Registry (localhost:8085)

### Entity Discovery & System

**EntitiesController** (`/Controllers/EntitiesController.cs`)
- `GET /api/entities` - Discover all entities (implements IEntity)
- `GET /api/entities/{id}` - Get specific entity
- Generic entity discovery endpoint for cross-service queries

**SystemController** (`/Controllers/SystemController.cs`)
- System-level operations and health checks

**HomeController** (`/Controllers/HomeController.cs`)
- Main dashboard and landing page

### Transformation & Jobs

**TransformationJobsController** (`/Controllers/TransformationJobsController.cs`)
- `GET /api/transformation/jobs` - List jobs (paginated, filterable)
- `GET /api/transformation/jobs/{id}` - Get job details
- `POST /api/transformation/jobs/{id}/cancel` - Cancel running job
- `POST /api/transformation/jobs/{id}/retry` - Retry failed job
- `DELETE /api/transformation/jobs/{id}` - Delete job
- `POST /api/transformation/jobs/cleanup` - Remove old jobs
- `GET /api/transformation/jobs/stats` - Job statistics
  - Total, active, completed, failed counts
  - Per-orchestration-engine breakdown
- **Job Orchestration Engines:**
  - LocalQueue (default)
  - Hangfire
  - Airflow
  - Spark

**TransformationRulesController** (`/Controllers/TransformationRulesController.cs`)
- CRUD for transformation rules (field-level transformations)

**TransformationConfigController** (`/Controllers/TransformationConfigController.cs`)
- Entity type transformation configuration

**TransformationHistoryController** (`/Controllers/TransformationHistoryController.cs`)
- Query historical transformation records

**TransformationDebugController** (`/Controllers/TransformationDebugController.cs`)
- Debugging and diagnostic endpoints

**TransformationOrchestrationController** (`/Controllers/TransformationOrchestrationController.cs`)
- Orchestration engine management and health

### Sync & Configuration

**SyncApiController** (`/Controllers/SyncApiController.cs`)
- Sync API endpoints for manual triggering

**SyncTestController** (`/Controllers/SyncTestController.cs`)
- Testing sync functionality

---

## Models (13 Core)

### User & Authentication

**User** (`/Models/User.cs`)
- **Fields:**
  - `Id` (int), `Guid` mapping
  - `FirstName`, `LastName`, `Email` (unique), `Phone`
  - `Department`, `JobTitle`, `Address`, `City`, `Country`
  - `DateOfBirth`, `Bio`, `IsActive`
- **Auth Fields:**
  - `PasswordHash` (BCrypt), `SecurityStamp`
  - `EmailConfirmed`, `MfaEnabled`
  - `LockoutEnd` (2FA lockout timer), `AccessFailedCount`
- **Transformation Fields:**
  - `RawData` (JSON before transformation)
  - `TransformedData` (JSON after transformation)
  - `GeneratedFields` (computed fields)
  - `LastTransformedAt`, `TransformationMode`
- **Navigation:** UserRoles, RefreshTokens, SecurityQuestions

**RefreshToken** (`/Models/RefreshToken.cs`)
- JWT token rotation
- Token + ExpiresAt
- Enables token revocation

**UserSecurityQuestion** (`/Models/UserSecurityQuestion.cs`)
- MFA via security questions (3 required)
- QuestionId, AnswerHash (BCrypt), Verified

**PasswordResetToken** (`/Models/PasswordResetToken.cs`)
- Password reset flow tokens
- ExpiryTime, Used

### RBAC Models

**Role** (`/Models/Role.cs`)
- `RoleName` (unique), `DisplayName`, `Description`
- `IsSystemRole`, `IsActive`
- System roles: **Administrators** (full access), **AllUsers** (view access)
- Navigation: UserRoles, RolePermissions

**UserRole** (`/Models/UserRole.cs`)
- M2M: User ↔ Role
- AssignedAt timestamp

**Permission** (defined in data models)
- `PermissionName` (unique), `Description`, `Category`
- IsActive
- Navigation: RolePermissions

**RolePermission** (`/Models/RolePermission.cs`)
- M2M: Role ↔ Permission
- AssignedAt timestamp

### Field Mapping

**FieldMapping** (`/Models/FieldMapping.cs`)
- `EntityType`, `TargetSchemaSubject` (Kafka Schema Registry subject)
- `SourceFieldName`, `TargetFieldName`
- `MappingType`: direct, rule, calculated
- `TransformationRuleId` (FK), `CustomExpression`
- `IsDefault`, `IsActive`, `Priority`
- **DTOs:**
  - `FieldMappingDto` - Read
  - `CreateFieldMappingRequest` - Write
  - `UpdateFieldMappingRequest` - Update
  - `AutoMapRequest` - Bulk creation

### Transformation & Configuration

**ConfigItem** (`/Models/ConfigItem.cs`)
- Key-value runtime configuration

**UserChangeEvent** (`/Models/UserChangeEvent.cs`)
- Kafka event payload
- `EventType`: Created, Updated, Deleted
- User data snapshot

**SyncHistory** (`/Models/SyncHistory.cs`)
- Audit trail for sync operations
- `SyncType`, `Status`, `Timestamp`
- `RecordsAffected`, `ErrorMessage`

---

## Services (20+)

### User Management

**UserService** (`/Services/UserService.cs`)
- CRUD with transformation integration
- Calls `IIntegratedTransformationService` (TransformationEngine)
- Auto-syncs via `IUserSyncService`
- Stores RawData + TransformedData for audit

### Authentication Services

**JwtService** (`/Services/JwtService.cs`)
- `GenerateAccessTokenAsync(userId)` - Creates JWT (60min default)
- `GenerateRefreshTokenAsync(user)` - Creates refresh token (7day)
- `ValidateTokenAsync(token)` - Verifies signature + expiry
- `ExtractUserIdFromExpiredToken(token)` - For refresh flow

**PasswordService** (`/Services/PasswordService.cs`)
- `HashPasswordAsync(password)` - BCrypt (work factor 12)
- `VerifyPasswordAsync(hash, password)` - Constant-time comparison
- `GenerateSecurityStampAsync()` - For token invalidation

**MfaService** (`/Services/MfaService.cs`)
- `SetupSecurityQuestionsAsync(user, questions)` - MFA setup
- `VerifySecurityAnswersAsync(user, answers)` - MFA validation
- Validates question uniqueness

**EmailService** (`/Services/EmailService.cs`)
- `SendVerificationEmailAsync()` - Email confirmation
- `SendPasswordResetEmailAsync()` - Reset link
- `SendSecurityAlertAsync()` - Security notifications

### Authorization Services

**PermissionService** (`/Services/PermissionService.cs`)
- `HasPermissionAsync(userId, permission)` - Check RBAC
- `HasViewPermissionAsync(userId, entityType)` - View access
- System Administrator bypass
- AllUsers role grants view access
- Extensible for ABAC via `IEffectivePermissionCalculator`

### Kafka & Sync Services

**KafkaProducerService** (`/Services/KafkaProducerService.cs`)
- Lazy producer initialization
- Publishes `UserChangeEvent` to Kafka
- Routes to raw/final topic based on enrichment config
- Syncs to `SyncHistory` table

**ConfigurableKafkaProducerService** (`/Services/ConfigurableKafkaProducerService.cs`)
- Configurable producer with serialization strategy
- JSON + Avro support
- Schema Registry integration

**HotReloadKafkaProducerService** (`/Services/HotReloadKafkaProducerService.cs`)
- Hot-reload on config changes
- Monitors `Kafka.BootstrapServers`, `Kafka.Topic`
- Lazy reinitialize on config change

**KafkaEnrichmentService** (`/Services/KafkaEnrichmentService.cs`)
- Background service for enriching raw messages
- Transformation pipeline: raw → enriched topics

**UserSyncService** (`/Services/UserSyncService.cs`)
- Multi-strategy sync:
  - **Kafka** - Primary (event-driven)
  - **Direct** - Direct database writes
  - **HTTP** - API polling
  - **All** - Parallel Kafka + HTTP
  - **Fallback** - HTTP if Kafka fails
- Optional schema validation pre-publish
- SignalR notifications
- SyncHistory logging

### Schema & Mapping Services

**EntitySchemaBuilder** (`/Services/EntitySchemaBuilder.cs`)
- Dynamic schema discovery via reflection
- Extracts fields with `[Description]` attribute
- Returns schema metadata for UI

**FieldMappingService** (`/Services/FieldMappingService.cs`)
- CRUD field mappings
- Auto-generate defaults (same-name matching)
- Revert to defaults
- Supports direct/rule/calculated types

**SchemaRegistryService** (`/Services/SchemaRegistry/SchemaRegistryService.cs`)
- Kafka Schema Registry client
- `GetSchemaAsync(subject, version)` - Retrieve schema
- `RegisterSchemaAsync(subject, schema)` - Register new schema
- `ValidateDataAgainstSchemaAsync(data, subject)` - Pre-publish validation
- Subject management

### Configuration & History Services

**ConfigService** (`/Services/ConfigService.cs`)
- Database-backed configuration
- `GetValueAsync(key)`, `SetValueAsync(key, value)`
- Priority: Env vars > DB > appsettings
- `GetBreakGlassAdminConfigAsync()` - Get admin override config

**SyncHistoryService** (`/Services/SyncHistoryService.cs`)
- Log all sync operations
- RecordsAffected, Status, ErrorMessage
- Audit trail for compliance

**SyncNotificationService** (`/Services/SyncNotificationService.cs`)
- SignalR real-time notifications
- Broadcast sync status updates

**PaginationHelper** (`/Services/PaginationHelper.cs`)
- Pagination utilities for list endpoints

### Serialization Services

**AvroMessageSerializer** (`/Services/Serialization/AvroMessageSerializer.cs`)
- Avro message serialization
- Schema Registry integration

**MessageSerializer** (`/Services/Serialization/MessageSerializer.cs`)
- Generic message serialization wrapper

---

## Database Schema

**ApplicationDbContext** (`/Data/ApplicationDbContext.cs`)

### Tables

| Table | Columns | Purpose |
|-------|---------|---------|
| Users | Id, Email, FirstName, LastName, PasswordHash, ... | Primary user data |
| Roles | Id, RoleName, IsSystemRole | RBAC roles |
| UserRoles | UserId, RoleId, AssignedAt | M2M user ↔ role |
| Permissions | Id, PermissionName, Category | Permission definitions |
| RolePermissions | RoleId, PermissionId, AssignedAt | M2M role ↔ permission |
| RefreshTokens | Id, UserId, Token, ExpiresAt | JWT token rotation |
| UserSecurityQuestions | Id, UserId, QuestionId, AnswerHash | MFA |
| PasswordResetTokens | Id, UserId, Token, ExpiryTime | Password reset |
| FieldMappings | Id, EntityType, SourceFieldName, TargetFieldName | Field mappings |
| TransformationConfigs | Id, EntityType, Mode | Transformation config |
| TransformationRules | Id, EntityType, RuleName, RuleType | Transformation rules |
| TransformationJobQueue | Id, EntityType, Status, JobId | Job queue |
| TransformationHistory | Id, EntityId, EntityType, TransformedData | Audit trail |
| Config | Id, Key, Value, UpdatedAt | Runtime config |
| SyncHistory | Id, SyncType, Status, RecordsAffected | Sync audit trail |

### Key Migrations

1. `AddTransformationSupport` - Transformation tables
2. `AddAuthenticationAndRoles` - Auth + RBAC
3. `AddPasswordResetToken` - Password reset flow
4. `AddOrchestrationEngineFields` - Job orchestration
5. `AddPermissionsAndRolePermissions` + seeding
6. `AddFieldMappingsTable` - Field mapping
7. `AddTargetSchemaSubjectToFieldMappings` - Schema subject mapping

---

## Key Features

### User CRUD with Transformation

```csharp
// User creation flow
var user = new User { FirstName = "John", LastName = "Doe", Email = "john@example.com" };
await _userService.CreateAsync(user);

// Internally:
// 1. Store RawData (original input)
// 2. Apply transformations (normalize email, generate fullname)
// 3. Store TransformedData
// 4. Validate against schema
// 5. Publish to Kafka (user-changes)
// 6. Auto-assign AllUsers role
// 7. Log to SyncHistory
```

### JWT + Cookie Dual Authentication

- **Web UI:** Cookie-based (8hr sliding expiry)
- **APIs:** JWT Bearer tokens (60min access + 7day refresh)
- **Shared Secret:** Common across all services
- **MFA:** Security questions (3 required)

### RBAC Permission System

```json
Roles:
  - Administrators (full access)
  - AllUsers (view access, auto-assigned)
  - Custom roles (define permissions)

Permissions by Category:
  - User.View, User.Create, User.Update, User.Delete
  - Role.View, Role.Manage
  - Transformation.View, Transformation.Manage
```

### Multi-Strategy Sync

| Strategy | Use Case | Pros | Cons |
|----------|----------|------|------|
| Kafka | Real-time, decoupled | Fast, replay | Complexity |
| HTTP | Legacy, polling | Simple | Latency |
| Direct | Testing, fallback | Immediate | Tight coupling |
| Fallback | Reliability | Resilient | Dual pub/sub |
| All | Consistency | Guaranteed | Overhead |

### Field Mapping & Schema Registry

- Map user fields to target schema subjects
- Auto-discover schema from entity types
- Support direct, rule-based, calculated mappings
- Validate before Kafka publish

### Transformation Engine Integration

- **Sidecar Mode:** In-process transformations
- **Seeded Rules:**
  - Normalize email (lowercase)
  - Generate full name (FirstName + LastName)
  - Format phone (regex)
  - Expand department (lookup)
  - Calculate age (from DateOfBirth)
  - Etc.

### Break Glass Admin

- Configured user (admin@system.local)
- Full system access override
- Config-driven: `BreakGlassAdmin:UserId`
- Auto-configured on startup

---

## API Reference

### User Endpoints

```bash
# List users
GET /api/users?page=1&pageSize=10

# Create user
POST /api/users
{
  "firstName": "John",
  "lastName": "Doe",
  "email": "john@example.com",
  "department": "Engineering"
}

# Update user
PUT /api/users/123
{
  "firstName": "Jane",
  "department": "Marketing"
}

# Delete user
DELETE /api/users/123

# Search users
GET /api/users/search?query=john&dept=Engineering
```

### Authentication Endpoints

```bash
# Login
POST /auth/login
{ "email": "user@example.com", "password": "..." }
→ Returns JWT access token + refresh token

# Refresh token
POST /auth/refresh
{ "refreshToken": "..." }

# Logout
POST /auth/logout

# Forgot password
POST /auth/forgot-password
{ "email": "user@example.com" }

# Reset password
POST /auth/reset-password
{ "token": "...", "newPassword": "..." }
```

### Role Endpoints

```bash
# List roles
GET /api/roles

# Create role
POST /api/roles
{ "roleName": "Manager", "description": "..." }

# Assign user to role
POST /api/roles/123/users/456

# Update role permissions
POST /api/roles/123/permissions
{ "permissionIds": [1, 2, 3] }
```

### Field Mapping Endpoints

```bash
# Auto-map fields
POST /api/field-mappings/auto-map
{ "entityType": "User" }

# Get mappings for entity
GET /api/field-mappings/User

# Create custom mapping
POST /api/field-mappings
{
  "entityType": "User",
  "sourceFieldName": "FirstName",
  "targetFieldName": "given_name",
  "mappingType": "direct"
}
```

---

## Configuration Guide

### appsettings.json Structure

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=inventorypoc_users;..."
  },
  "Jwt": {
    "Secret": "very-long-secret-key-32-chars-min",
    "Issuer": "UserManagementService",
    "Audience": "InventorySystem",
    "AccessTokenExpiryMinutes": 60,
    "RefreshTokenExpiryDays": 7
  },
  "Kafka": {
    "Enabled": true,
    "BootstrapServers": "localhost:9092",
    "Topic": "user-changes",
    "GroupId": "user-management-group",
    "EnableAutoCommit": false
  },
  "SchemaRegistry": {
    "Url": "http://localhost:8085",
    "Provider": "Confluent"
  },
  "Transformation": {
    "Enabled": true,
    "DefaultMode": "Sidecar",
    "FallbackToExternal": true
  },
  "Sync": {
    "Strategy": "Kafka",
    "SkipValidation": false
  }
}
```

---

## Development Guide

### Adding a New User Role

1. Add role to seeding in `DbInitializer.Initialize()`
2. Define permissions for the role
3. Create `RolePermission` associations
4. Add UI/API endpoints to manage the role

### Adding a New Permission

1. Define in `Permission` model or seeding
2. Add to `PermissionsController`
3. Update `PermissionService` with checks if needed
4. Link to roles in UI

### Adding a Transformation Rule

1. Create `TransformationRule` in database
2. Set RuleType (Format, Custom, RegexReplace, Lookup)
3. Configure parameters in JSON
4. Test with `TransformationDebugController`

### Enabling Kafka Publishing

1. Set `Kafka.Enabled = true` in config
2. Verify `Kafka.BootstrapServers` is correct
3. Check InventoryService is running to consume
4. Monitor via `docker exec kafka_local kafka-topics --list --bootstrap-server localhost:9092`

---

## Integration Points

### Consumed By

- **InventoryService** - Subscribes to user-changes topic
- **EffectivePolicyService** - Subscribes to user-changes for permission recalc
- **DiscoveryService** - Optional caching of user data

### Depends On

- **Schema Registry** - Validate Avro schemas pre-publish
- **Kafka** - Event bus
- **PostgreSQL** - User data store
- **TransformationEngine** - Optional enrichment (sidecar or external)

---

## Troubleshooting

| Issue | Cause | Solution |
|-------|-------|----------|
| User not syncing to Inventory | Kafka disabled | Set `Kafka.Enabled = true` |
| Transformation not applying | Rules not seeded | Check `TransformationRuleSeeder` ran on startup |
| Permission denied | Role not assigned | Assign user to role with permission |
| Email sending fails | SMTP not configured | Set `EmailService` config |
| Schema validation fails | Field type mismatch | Check `FieldDefinition` types match User model |

---

## References

- [System Architecture](../SYSTEM_ARCHITECTURE.md)
- [Kafka Architecture](../docs/KAFKA_ARCHITECTURE.md)
- [Authentication Guide](../docs/AUTH_ARCHITECTURE.md)
- [Transformation Engine](../docs/TRANSFORMATION_ENGINE_ARCHITECTURE.md)
