# User Management Service - Complete Setup Guide

## Table of Contents

1. [Quick Start](#quick-start)
2. [Prerequisites](#prerequisites)
3. [Database Setup](#database-setup)
4. [Redis Setup](#redis-setup)
5. [Kafka Setup](#kafka-setup)
6. [Service Configuration](#service-configuration)
7. [Running Migrations](#running-migrations)
8. [Verification](#verification)
9. [Troubleshooting](#troubleshooting)

---

## Quick Start

For the impatient, here's the 5-minute setup:

```bash
# 1. Start infrastructure (from InventorySystem root)
cd /Users/jason.yokota/Code/InventorySystem
docker-compose -f docker-compose.local.yml up -d

# 2. Verify infrastructure
docker ps | grep -E "postgres|redis|kafka"

# 3. Run migrations
cd /Users/jason.yokota/Code/UserManagementService
dotnet ef database update --context ApplicationDbContext

# 4. Start service
dotnet run

# 5. Verify
curl http://localhost:5003/health
```

---

## Prerequisites

### Required Software

- **.NET 10.0 SDK** or later
  ```bash
  dotnet --version  # Should be 10.0+
  ```

- **Docker Desktop** (for infrastructure)
  ```bash
  docker --version
  docker-compose --version
  ```

- **Entity Framework Core Tools**
  ```bash
  dotnet tool install --global dotnet-ef
  dotnet tool update --global dotnet-ef
  ```

### Infrastructure Components

- PostgreSQL 14+
- Redis 7+
- Apache Kafka 3.5+
- Kafka Schema Registry

All infrastructure is provided via Docker Compose.

---

## Database Setup

### Automatic Setup (Recommended)

The service uses **Entity Framework Core migrations** for automatic database setup.

#### 1. Start PostgreSQL

```bash
cd /Users/jason.yokota/Code/InventorySystem
docker-compose -f docker-compose.local.yml up -d postgres
```

Wait for PostgreSQL to be ready:
```bash
docker logs inventorypoc-postgres --tail 20
# Look for: "database system is ready to accept connections"
```

#### 2. Verify Connection

```bash
docker exec -it inventorypoc-postgres psql -U postgres -c "\l"
```

You should see the `inventorypoc` database listed.

#### 3. Run All Migrations

```bash
cd /Users/jason.yokota/Code/UserManagementService
dotnet ef database update --context ApplicationDbContext
```

This will:
- Create all tables
- Add indexes
- Seed initial data
- Apply all pending migrations

#### 4. Verify Database Schema

```bash
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc -c "\dt"
```

Expected tables:
- `Users`
- `Roles`
- `Permissions`
- `RolePermissions`
- `UserRoles`
- `FieldMappings`
- `SchemaChangeLogs`
- `TransformationRules`
- `OutboxMessages`
- `__EFMigrationsHistory`

#### 5. Check Important Columns

```bash
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc << 'SQL'
-- FieldMappings columns (including IsCommitted for pending state tracking)
\d "FieldMappings"

-- Users columns (including EffectivePolicy for authorization)
\d "Users"

-- SchemaChangeLogs for audit trail
\d "SchemaChangeLogs"
SQL
```

### Manual Setup (If Needed)

If migrations fail or you need to start fresh:

```bash
# Drop and recreate database
docker exec -it inventorypoc-postgres psql -U postgres << 'SQL'
DROP DATABASE IF EXISTS inventorypoc;
CREATE DATABASE inventorypoc;
\c inventorypoc
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";
SQL

# Rerun migrations
dotnet ef database update --context ApplicationDbContext
```

### Database Schema Overview

#### Users Table
```sql
CREATE TABLE "Users" (
    "Id" integer PRIMARY KEY,
    "Username" varchar(100) NOT NULL UNIQUE,
    "Email" varchar(255) NOT NULL,
    "FirstName" varchar(100),
    "LastName" varchar(100),
    "Department" varchar(100),
    "JobTitle" varchar(100),
    "PasswordHash" text,
    "IsActive" boolean DEFAULT true,
    "EffectivePolicy" jsonb,  -- For authorization policies
    "PolicyLastEvaluated" timestamp,
    "CreatedAt" timestamp DEFAULT NOW(),
    "UpdatedAt" timestamp,
    INDEX "IX_Users_Email",
    INDEX "IX_Users_Username",
    INDEX "IX_Users_IsActive"
);
```

#### FieldMappings Table (with Pending State Tracking)
```sql
CREATE TABLE "FieldMappings" (
    "Id" serial PRIMARY KEY,
    "EntityType" varchar(50) NOT NULL,
    "TargetSchemaSubject" varchar(200) NOT NULL,
    "SourceFieldName" varchar(100),
    "TargetFieldName" varchar(100) NOT NULL,
    "MappingType" varchar(20) NOT NULL,
    "TransformationRuleId" integer,
    "CustomExpression" text,
    "Priority" integer DEFAULT 0,
    "IsActive" boolean DEFAULT true,
    "IsCommitted" boolean DEFAULT false,  -- NEW: Tracks Kafka commit status
    "CreatedAt" timestamp DEFAULT NOW(),
    "UpdatedAt" timestamp,
    "CommittedAt" timestamp,              -- NEW: When committed to Kafka
    "CommittedBy" text,                   -- NEW: Who committed
    UNIQUE ("EntityType", "TargetSchemaSubject", "TargetFieldName"),
    INDEX "IX_FieldMappings_EntityType",
    INDEX "IX_FieldMappings_IsCommitted"  -- For filtering pending mappings
);
```

#### SchemaChangeLogs Table
```sql
CREATE TABLE "SchemaChangeLogs" (
    "Id" serial PRIMARY KEY,
    "TargetSchemaSubject" varchar(200) NOT NULL,
    "ChangeType" varchar(50) NOT NULL,
    "FieldName" varchar(100),
    "PreviousVersion" varchar(20),
    "NewVersion" varchar(20),
    "ChangeDescription" text,
    "ModifiedBy" varchar(255),
    "ModifiedAt" timestamp DEFAULT NOW(),
    INDEX "IX_SchemaChangeLogs_TargetSchemaSubject",
    INDEX "IX_SchemaChangeLogs_ModifiedAt"
);
```

### Important Indexes

All indexes are created automatically via migrations. Key indexes:

```sql
-- User lookups
CREATE INDEX "IX_Users_Email" ON "Users" ("Email");
CREATE INDEX "IX_Users_Username" ON "Users" ("Username");
CREATE INDEX "IX_Users_IsActive" ON "Users" ("IsActive");

-- Field mapping queries
CREATE INDEX "IX_FieldMappings_EntityType" ON "FieldMappings" ("EntityType");
CREATE INDEX "IX_FieldMappings_IsCommitted" ON "FieldMappings" ("IsCommitted");
CREATE INDEX "IX_FieldMappings_TargetSchemaSubject" ON "FieldMappings" ("TargetSchemaSubject");

-- Schema change auditing
CREATE INDEX "IX_SchemaChangeLogs_TargetSchemaSubject" ON "SchemaChangeLogs" ("TargetSchemaSubject");
CREATE INDEX "IX_SchemaChangeLogs_ModifiedAt" ON "SchemaChangeLogs" ("ModifiedAt");

-- Role-based access control
CREATE INDEX "IX_UserRoles_UserId" ON "UserRoles" ("UserId");
CREATE INDEX "IX_UserRoles_RoleId" ON "UserRoles" ("RoleId");
CREATE INDEX "IX_RolePermissions_RoleId" ON "RolePermissions" ("RoleId");
CREATE INDEX "IX_RolePermissions_PermissionId" ON "RolePermissions" ("PermissionId");
```

---

## Redis Setup

### Start Redis

```bash
cd /Users/jason.yokota/Code/InventorySystem
docker-compose -f docker-compose.local.yml up -d redis
```

### Verify Redis

```bash
# Check connection
docker exec -it inventorypoc-redis redis-cli ping
# Expected output: PONG

# Check memory info
docker exec -it inventorypoc-redis redis-cli info memory
```

### Redis Usage in Service

The service uses Redis for:

1. **User Role Cache** - Fast RBAC lookups
2. **Permission Cache** - Cached effective policies
3. **Session Management** - User sessions (future)

### Redis Configuration

In `appsettings.json`:
```json
{
  "Redis": {
    "Configuration": "localhost:6379",
    "InstanceName": "UserManagement:",
    "AbsoluteExpirationRelativeToNow": "01:00:00",
    "SlidingExpiration": "00:20:00"
  }
}
```

### Redis Key Patterns

```bash
# View cached keys
docker exec -it inventorypoc-redis redis-cli KEYS "UserManagement:*"

# Example keys:
# UserManagement:user:roles:123
# UserManagement:user:permissions:123
# UserManagement:role:permissions:admin
```

### Clear Redis Cache

```bash
# Clear all UserManagement keys
docker exec -it inventorypoc-redis redis-cli --scan --pattern "UserManagement:*" | xargs -L 1 docker exec -i inventorypoc-redis redis-cli DEL

# Or flush entire Redis
docker exec -it inventorypoc-redis redis-cli FLUSHALL
```

---

## Kafka Setup

### Start Kafka Infrastructure

```bash
cd /Users/jason.yokota/Code/InventorySystem
docker-compose -f docker-compose.local.yml up -d kafka schema-registry
```

### Verify Kafka

```bash
# Check Kafka is running
docker logs inventorypoc-kafka --tail 50

# Check Schema Registry
curl http://localhost:8081/subjects
# Expected: [] or list of subjects
```

### Required Topics

The service uses these Kafka topics (auto-created):

1. **user-changes** - User CRUD events
2. **role-changes** - Role CRUD events
3. **field-mapping-changes** - Field mapping events
4. **schema-changes** - Schema registry events

### Manually Create Topics (Optional)

```bash
docker exec -it inventorypoc-kafka kafka-topics \
  --bootstrap-server localhost:9092 \
  --create \
  --topic user-changes \
  --partitions 3 \
  --replication-factor 1

docker exec -it inventorypoc-kafka kafka-topics \
  --bootstrap-server localhost:9092 \
  --create \
  --topic role-changes \
  --partitions 3 \
  --replication-factor 1

docker exec -it inventorypoc-kafka kafka-topics \
  --bootstrap-server localhost:9092 \
  --create \
  --topic field-mapping-changes \
  --partitions 3 \
  --replication-factor 1
```

### Verify Topics

```bash
docker exec -it inventorypoc-kafka kafka-topics \
  --bootstrap-server localhost:9092 \
  --list
```

### Kafka Configuration

In `appsettings.json`:
```json
{
  "Kafka": {
    "BootstrapServers": "localhost:9092",
    "GroupId": "user-management-service",
    "SchemaRegistryUrl": "http://localhost:8081",
    "AutoOffsetReset": "earliest",
    "EnableAutoCommit": false
  }
}
```

### Test Kafka Connection

```bash
# Produce a test message
docker exec -it inventorypoc-kafka kafka-console-producer \
  --bootstrap-server localhost:9092 \
  --topic user-changes << EOF
{"test": "message"}
EOF

# Consume messages
docker exec -it inventorypoc-kafka kafka-console-consumer \
  --bootstrap-server localhost:9092 \
  --topic user-changes \
  --from-beginning \
  --max-messages 1
```

---

## Service Configuration

### Configuration Files

1. **appsettings.json** - Base configuration (committed to repo)
2. **appsettings.Development.json** - Development overrides (committed to repo)
3. **User Secrets** - Local secrets (NOT committed)

### Set User Secrets (Recommended)

```bash
cd /Users/jason.yokota/Code/UserManagementService

# Initialize user secrets
dotnet user-secrets init

# Set database password
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=inventorypoc;Username=postgres;Password=YOUR_PASSWORD"

# Set JWT secret
dotnet user-secrets set "Jwt:SecretKey" "your-secret-key-here-min-32-chars"

# Set Redis password (if using)
dotnet user-secrets set "Redis:Password" "your-redis-password"
```

### Environment Variables (Alternative)

```bash
# Set via environment
export ConnectionStrings__DefaultConnection="Host=localhost;Database=inventorypoc;Username=postgres;Password=YOUR_PASSWORD"
export Jwt__SecretKey="your-secret-key-here"

# Run service
dotnet run
```

### Verify Configuration

```bash
# Check what configuration is loaded
dotnet run -- --urls "http://localhost:5003"

# Look for startup logs:
# ✅ Connection string configured
# ✅ Redis connection successful
# ✅ Kafka producer initialized
# ✅ Schema Registry available at http://localhost:8081
```

---

## Running Migrations

### List All Migrations

```bash
dotnet ef migrations list --context ApplicationDbContext
```

### Apply All Pending Migrations

```bash
dotnet ef database update --context ApplicationDbContext
```

### Apply Specific Migration

```bash
# Roll forward to specific migration
dotnet ef database update AddFieldMappingCommitTracking --context ApplicationDbContext

# Roll back to specific migration
dotnet ef database update AddUsernameToUsers --context ApplicationDbContext
```

### Create New Migration

```bash
# After modifying models
dotnet ef migrations add YourMigrationName --context ApplicationDbContext
```

### Generate SQL Script (for Production)

```bash
# Generate idempotent SQL script
dotnet ef migrations script --context ApplicationDbContext --output migrations.sql --idempotent

# Apply in production
docker exec -i inventorypoc-postgres psql -U postgres -d inventorypoc < migrations.sql
```

### Migration Troubleshooting

#### Issue: Migration Fails with "Column Already Exists"

```bash
# Check what migration was last applied
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc -c \
  "SELECT \"MigrationId\", \"ProductVersion\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\" DESC LIMIT 5;"

# Manually add column if needed
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc << 'SQL'
ALTER TABLE "FieldMappings" ADD COLUMN IF NOT EXISTS "IsCommitted" boolean DEFAULT false;
ALTER TABLE "FieldMappings" ADD COLUMN IF NOT EXISTS "CommittedAt" timestamp with time zone;
ALTER TABLE "FieldMappings" ADD COLUMN IF NOT EXISTS "CommittedBy" text;
SQL

# Mark migration as applied
dotnet ef database update --context ApplicationDbContext
```

#### Issue: "Model has pending changes"

```bash
# Remove last migration
dotnet ef migrations remove --context ApplicationDbContext

# Recreate migration
dotnet ef migrations add YourMigrationName --context ApplicationDbContext

# Apply
dotnet ef database update --context ApplicationDbContext
```

---

## Verification

### 1. Check Database

```bash
# Connect to database
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc

# Verify tables
\dt

# Check row counts
SELECT 'Users' as table_name, COUNT(*) FROM "Users"
UNION ALL
SELECT 'Roles', COUNT(*) FROM "Roles"
UNION ALL
SELECT 'Permissions', COUNT(*) FROM "Permissions"
UNION ALL
SELECT 'FieldMappings', COUNT(*) FROM "FieldMappings";

# Verify indexes
SELECT tablename, indexname, indexdef 
FROM pg_indexes 
WHERE schemaname = 'public' 
  AND tablename IN ('Users', 'FieldMappings', 'SchemaChangeLogs')
ORDER BY tablename, indexname;
```

### 2. Check Redis

```bash
# Verify connection
docker exec -it inventorypoc-redis redis-cli ping

# Check memory usage
docker exec -it inventorypoc-redis redis-cli info memory | grep used_memory_human

# List keys
docker exec -it inventorypoc-redis redis-cli KEYS "*"
```

### 3. Check Kafka

```bash
# List topics
docker exec -it inventorypoc-kafka kafka-topics \
  --bootstrap-server localhost:9092 \
  --list

# Check Schema Registry
curl http://localhost:8081/subjects
curl http://localhost:8081/config
```

### 4. Test Service Endpoints

```bash
# Health check
curl http://localhost:5003/health

# Get users
curl http://localhost:5003/api/users | jq

# Get field mappings
curl "http://localhost:5003/api/fieldmapping/User/mappings?targetSchema=users-kafka-value" | jq

# Check Swagger UI
open http://localhost:5003/swagger
```

### 5. Verify All Features

```bash
# Test field mapping UI
open http://localhost:5003/FieldMappings

# Test dry-run
open http://localhost:5003/FieldMappings/Test

# Create a pending mapping and verify it persists after refresh
# 1. Create mapping -> Should show yellow "Pending" badge
# 2. Refresh page -> Should still show "Pending" badge (verifies DB persistence)
# 3. Commit -> Should show solid green line (committed state)
```

---

## Troubleshooting

### Database Connection Issues

**Symptom:** "Connection refused" or "password authentication failed"

```bash
# Check PostgreSQL is running
docker ps | grep postgres

# Check logs
docker logs inventorypoc-postgres

# Test connection
docker exec -it inventorypoc-postgres psql -U postgres -c "SELECT version();"

# Verify password in appsettings.json or user secrets
cat appsettings.Development.json | grep ConnectionString
```

### Redis Connection Issues

**Symptom:** "No connection is available to service this operation"

```bash
# Check Redis is running
docker ps | grep redis

# Test connection
docker exec -it inventorypoc-redis redis-cli ping

# Check Redis logs
docker logs inventorypoc-redis

# Restart Redis
docker-compose -f docker-compose.local.yml restart redis
```

### Kafka Connection Issues

**Symptom:** "Broker: Unknown topic or partition"

```bash
# Check Kafka is running
docker ps | grep kafka

# Check logs
docker logs inventorypoc-kafka --tail 100

# Restart Kafka and dependencies
docker-compose -f docker-compose.local.yml restart zookeeper kafka schema-registry
```

### Migration Issues

**Symptom:** "Failed to migrate database"

```bash
# Check current migration
dotnet ef migrations list --context ApplicationDbContext | grep "(Pending)"

# Try applying manually
dotnet ef database update --context ApplicationDbContext --verbose

# If all else fails, regenerate database
docker exec -it inventorypoc-postgres psql -U postgres << 'SQL'
DROP DATABASE IF EXISTS inventorypoc;
CREATE DATABASE inventorypoc;
SQL

dotnet ef database update --context ApplicationDbContext
```

### Service Won't Start

**Symptom:** "Address already in use" or "Port 5003 is already allocated"

```bash
# Find process using port 5003
lsof -ti:5003

# Kill the process
lsof -ti:5003 | xargs kill -9

# Or use different port
dotnet run --urls "http://localhost:5013"
```

### Pending Mappings Not Persisting

**Symptom:** Pending mappings disappear after page refresh

```bash
# Verify columns exist
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc << 'SQL'
SELECT column_name, data_type 
FROM information_schema.columns 
WHERE table_name = 'FieldMappings' 
  AND column_name IN ('IsCommitted', 'CommittedAt', 'CommittedBy');
SQL

# If missing, add them
docker exec -it inventorypoc-postgres psql -U postgres -d inventorypoc << 'SQL'
ALTER TABLE "FieldMappings" ADD COLUMN IF NOT EXISTS "IsCommitted" boolean DEFAULT false;
ALTER TABLE "FieldMappings" ADD COLUMN IF NOT EXISTS "CommittedAt" timestamp with time zone;
ALTER TABLE "FieldMappings" ADD COLUMN IF NOT EXISTS "CommittedBy" text;
SQL
```

---

## Production Deployment

### Prerequisites

1. External PostgreSQL database (managed or self-hosted)
2. External Redis instance (managed or self-hosted)
3. Kafka cluster (managed or self-hosted)
4. HTTPS/TLS certificates

### Database Migration Strategy

```bash
# Generate SQL script
dotnet ef migrations script \
  --context ApplicationDbContext \
  --output migrations.sql \
  --idempotent

# Review script
cat migrations.sql

# Apply in production (with backup first!)
pg_dump -h prod-db -U postgres inventorypoc > backup.sql
psql -h prod-db -U postgres -d inventorypoc < migrations.sql
```

### Environment Configuration

Use environment variables in production:

```bash
# Connection strings
export ConnectionStrings__DefaultConnection="Host=prod-db;Database=inventorypoc;Username=app_user;Password=${DB_PASSWORD};SSL Mode=Require"

# Redis
export Redis__Configuration="${REDIS_HOST}:6379,password=${REDIS_PASSWORD},ssl=true"

# Kafka
export Kafka__BootstrapServers="${KAFKA_BROKERS}"
export Kafka__SchemaRegistryUrl="${SCHEMA_REGISTRY_URL}"

# JWT
export Jwt__SecretKey="${JWT_SECRET}"
export Jwt__Issuer="https://yourdomain.com"
export Jwt__Audience="https://yourdomain.com"
```

### Health Checks

Configure Kubernetes or Docker health checks:

```yaml
# Kubernetes liveness probe
livenessProbe:
  httpGet:
    path: /health
    port: 5003
  initialDelaySeconds: 30
  periodSeconds: 10

# Readiness probe
readinessProbe:
  httpGet:
    path: /health/ready
    port: 5003
  initialDelaySeconds: 5
  periodSeconds: 5
```

---

## Additional Resources

- [Field Mapping Commit Workflow](FIELD_MAPPING_COMMIT_WORKFLOW.md)
- [Field Mapping Test UI Guide](FIELD_MAPPING_TEST_UI_GUIDE.md)
- [Authorization Flow Diagram](AUTHORIZATION_FLOW_DIAGRAM.md)
- [Service Architecture](SERVICE_ARCHITECTURE.md)
- [Development Guide](../InventorySystem/DEVELOPMENT.md)
- [Deployment Guide](../InventorySystem/DEPLOYMENT.md)

---

## Quick Reference

### Essential Commands

```bash
# Start infrastructure
docker-compose -f ../InventorySystem/docker-compose.local.yml up -d

# Run migrations
dotnet ef database update --context ApplicationDbContext

# Start service
dotnet run

# Health check
curl http://localhost:5003/health

# View logs
docker logs -f inventorypoc-postgres
docker logs -f inventorypoc-redis
docker logs -f inventorypoc-kafka
```

### Port Reference

- **5003** - User Management Service
- **5432** - PostgreSQL
- **6379** - Redis
- **9092** - Kafka
- **8081** - Schema Registry
- **8082** - Kafka REST Proxy (optional)
- **9000** - Kafka UI (optional)
