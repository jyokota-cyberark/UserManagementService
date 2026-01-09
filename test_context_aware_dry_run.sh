#!/bin/bash

# Context-Aware Field Transformation Dry Run Example
# This script demonstrates the preview API that shows exactly how field transformations
# work with policy/role context without actually triggering sync operations

echo "======================================================================"
echo "🧪 Context-Aware Field Transformation DRY RUN Example"
echo "======================================================================"
echo ""

# Configuration
BASE_URL="http://localhost:5003"
USER_ID=1  # System Administrator user

echo "📋 Test Configuration:"
echo "   Base URL: $BASE_URL"
echo "   User ID: $USER_ID"
echo ""

# Step 1: Check if service is running
echo "1️⃣  Checking if UserManagementService is running..."
if ! curl -s "$BASE_URL/api/users/$USER_ID" > /dev/null 2>&1; then
    echo "   ❌ Service not responding. Please start the service:"
    echo "      cd ~/Code/UserManagementService && dotnet run"
    exit 1
fi
echo "   ✅ Service is running"
echo ""

# Step 2: Get user info
echo "2️⃣  Fetching user information..."
USER_JSON=$(curl -s "$BASE_URL/api/users/$USER_ID")
USER_NAME=$(echo "$USER_JSON" | python3 -c "import sys, json; print(json.load(sys.stdin)['fullName'])" 2>/dev/null || echo "Unknown")
USER_DEPT=$(echo "$USER_JSON" | python3 -c "import sys, json; print(json.load(sys.stdin).get('department', 'N/A'))" 2>/dev/null || echo "N/A")
USER_TITLE=$(echo "$USER_JSON" | python3 -c "import sys, json; print(json.load(sys.stdin).get('jobTitle', 'N/A'))" 2>/dev/null || echo "N/A")

echo "   User: $USER_NAME"
echo "   Department: $USER_DEPT"
echo "   Job Title: $USER_TITLE"
echo ""

# Step 3: Check field mappings
echo "3️⃣  Checking field mappings for User -> user-changes-value..."
MAPPINGS_COUNT=$(curl -s "$BASE_URL/api/fieldmapping/User/mappings/user-changes-value" | python3 -c "import sys, json; print(len(json.load(sys.stdin)))" 2>/dev/null || echo "0")
echo "   Found $MAPPINGS_COUNT field mappings configured"
echo ""

# Step 4: Run the DRY RUN preview
echo "4️⃣  🔍 Running DRY RUN preview with context-aware transformations..."
echo "   Endpoint: POST $BASE_URL/api/fieldmapping/preview"
echo ""

PREVIEW_RESULT=$(curl -s -X POST "$BASE_URL/api/fieldmapping/preview" \
  -H "Content-Type: application/json" \
  -d "{\"userId\": $USER_ID, \"targetSchemaSubject\": \"user-changes-value\", \"activeOnly\": true}")

# Check if preview succeeded
if echo "$PREVIEW_RESULT" | grep -q "error"; then
    echo "   ❌ Preview failed:"
    echo "$PREVIEW_RESULT" | python3 -m json.tool
    exit 1
fi

echo "   ✅ Preview completed successfully!"
echo ""

# Step 5: Display results
echo "======================================================================"
echo "📊 DRY RUN RESULTS"
echo "======================================================================"
echo ""

# User Context
echo "👤 USER CONTEXT:"
echo "$PREVIEW_RESULT" | python3 << 'PYTHON'
import sys, json
data = json.load(sys.stdin)
user = data['user']
print(f"   Name: {user['fullName']}")
print(f"   Email: {user['email']}")
print(f"   Department: {user['department']}")
print(f"   Job Title: {user['jobTitle']}")
print(f"   Status: {'Active' if user['isActive'] else 'Inactive'}")
print(f"   Roles: {', '.join(user['roles'])}")
PYTHON
echo ""

# Evaluation Context
echo "🔐 EVALUATION CONTEXT:"
echo "$PREVIEW_RESULT" | python3 << 'PYTHON'
import sys, json
data = json.load(sys.stdin)
ctx = data['context']
print(f"   Principal ID: {ctx['principalId']}")
print(f"   Principal Type: {ctx['principalType']}")
print(f"   Role Names: {', '.join(ctx['roleNames'])}")
print(f"   Attributes:")
for key, value in ctx['attributes'].items():
    print(f"      - {key}: {value}")
PYTHON
echo ""

# Summary Statistics
echo "📈 TRANSFORMATION SUMMARY:"
echo "$PREVIEW_RESULT" | python3 << 'PYTHON'
import sys, json
data = json.load(sys.stdin)
summary = data['summary']
print(f"   Total Mappings: {summary['totalMappings']}")
print(f"   Direct Mappings: {summary['directMappings']}")
print(f"   Calculated Mappings: {summary['calculatedMappings']}")
print(f"   Source Fields: {summary['sourceFieldCount']}")
print(f"   Transformed Fields: {summary['transformedFieldCount']}")
print(f"   New Fields Added: {len(summary['newFieldsAdded'])}")
if summary['newFieldsAdded']:
    print(f"   New Field Names: {', '.join(summary['newFieldsAdded'])}")
PYTHON
echo ""

# Calculated Field Details
echo "🧮 CALCULATED FIELDS (Context-Aware):"
echo "$PREVIEW_RESULT" | python3 << 'PYTHON'
import sys, json
data = json.load(sys.stdin)
details = data['mappingDetails']

calculated = [d for d in details if d['mappingType'] in ['calculated', 'computed']]

if not calculated:
    print("   No calculated fields found.")
else:
    for i, detail in enumerate(calculated, 1):
        print(f"\n   {i}. {detail['targetField']}")
        print(f"      Expression: {detail.get('expression', 'N/A')}")
        print(f"      Calculated Value: {detail.get('calculatedValue', 'null')}")
        print(f"      Notes: {detail.get('evaluationNotes', '')}")
PYTHON
echo ""

# Show sample of transformed data
echo "💾 SAMPLE TRANSFORMED DATA:"
echo "$PREVIEW_RESULT" | python3 << 'PYTHON'
import sys, json
data = json.load(sys.stdin)
transformed = data['transformedData']

# Show first 10 fields
count = 0
for key, value in list(transformed.items())[:10]:
    if isinstance(value, str) and len(value) > 50:
        value = value[:47] + "..."
    print(f"   {key}: {value}")
    count += 1

if len(transformed) > 10:
    print(f"   ... and {len(transformed) - 10} more fields")
PYTHON
echo ""

echo "======================================================================"
echo "✅ DRY RUN COMPLETE"
echo "======================================================================"
echo ""
echo "💡 Key Points:"
echo "   - This was a DRY RUN - no actual data was modified"
echo "   - Calculated fields used role context (${USER_NAME}'s roles)"
echo "   - Field mappings can access context.principal.roleNames.contains(...)"
echo "   - Department and job title are available as context.principal.department"
echo ""
echo "📝 To see full JSON output:"
echo "   curl -X POST $BASE_URL/api/fieldmapping/preview \\"
echo "     -H 'Content-Type: application/json' \\"
echo "     -d '{\"userId\": $USER_ID}' | python3 -m json.tool"
echo ""
