# User Management Service

A comprehensive microservice for managing users, roles, permissions, and field mappings with Kafka Schema Registry integration.

## Quick Start

```bash
# Automated setup (recommended)
cd /Users/jason.yokota/Code/InventorySystem
./setup-system.sh

# Or manual setup
docker-compose -f docker-compose.local.yml up -d
cd /Users/jason.yokota/Code/UserManagementService
dotnet ef database update --context ApplicationDbContext
dotnet run
```

## 📖 Documentation

- **[Complete Setup Guide](SETUP.md)** - Database, Redis, Kafka, migrations, troubleshooting
- **[Field Mapping Commit Workflow](FIELD_MAPPING_COMMIT_WORKFLOW.md)** - Pending mapping workflow
- **[Field Mapping Test Guide](FIELD_MAPPING_TEST_UI_GUIDE.md)** - Testing the UI
- **[Service Architecture](SERVICE_ARCHITECTURE.md)** - Architecture overview
- **[Authorization Flow](AUTHORIZATION_FLOW_DIAGRAM.md)** - Authorization implementation

## Features

- **User Management** - CRUD operations with PostgreSQL
- **Role-Based Access Control** - Roles, permissions, policy evaluation
- **Field Mapping** - Dynamic field mapping with Kafka Schema Registry
  - Pending state tracking (survives page refreshes)
  - Batch commit to Kafka with confirmation
  - Visual mapping editor with connection lines
  - Calculated fields with JavaScript expressions
- **Redis Caching** - Fast role/permission lookups
- **Kafka Integration** - Event streaming and schema management
- **Audit Trail** - Schema change logging

## API Endpoints

```bash
# Health
GET /health

# Users
GET    /api/users
GET    /api/users/{id}
POST   /api/users
PUT    /api/users/{id}
DELETE /api/users/{id}

# Roles
GET    /api/roles
POST   /api/roles
GET    /api/roles/{id}/permissions

# Field Mappings
GET    /api/fieldmapping/{entityType}/mappings
POST   /api/fieldmapping/{entityType}/mappings
PUT    /api/fieldmapping/mappings/{id}
DELETE /api/fieldmapping/mappings/{id}
POST   /api/fieldmapping/batch-create-fields  # Commit pending mappings

# Schema Registry
GET    /api/fieldmapping/schema/{subject}
POST   /api/fieldmapping/schema/{subject}/fields
```

## Web UI

- **Field Mappings**: http://localhost:5003/FieldMappings
- **Dry Run Test**: http://localhost:5003/FieldMappings/Test
- **Swagger**: http://localhost:5003/swagger

## Technology Stack

- **Framework**: ASP.NET Core 10.0
- **Database**: PostgreSQL 14+ (via EF Core)
- **Caching**: Redis 7+
- **Messaging**: Apache Kafka 3.5+
- **Schema**: Confluent Schema Registry
- **UI**: Razor Pages, Bootstrap 5, JavaScript ES6

## Port

- **5003** - HTTP endpoint

## Dependencies

- **PostgreSQL** (port 5432) - User and mapping data
- **Redis** (port 6379) - Role/permission cache
- **Kafka** (port 9092) - Event streaming
- **Schema Registry** (port 8081) - Avro schema management