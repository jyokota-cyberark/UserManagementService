# 🎯 Field Mapping Test UI - Quick Reference

## Start & Access

```bash
# 1. Start service
cd ~/Code/UserManagementService && dotnet run

# 2. Open browser
open http://localhost:5003/FieldMappingTest
```

## UI Layout

```
┌─────────────────────────────────────────────────────────┐
│  ⚙️  TEST CONFIGURATION                                 │
│  ┌──────────────┬──────────────┬──────────────┐        │
│  │ Select User  │ Schema       │ Options       │        │
│  │ [Dropdown]   │ [Dropdown]   │ [Checkboxes] │        │
│  │              │              │ [Run Button]  │        │
│  └──────────────┴──────────────┴──────────────┘        │
└─────────────────────────────────────────────────────────┘

┌──────────────────────┬──────────────────────────────────┐
│ 👤 USER CONTEXT      │ 🛡️  EVALUATION CONTEXT           │
│ • ID, Name, Email    │ • Principal ID & Type            │
│ • Department & Title │ • Role Names                     │
│ • Status & Roles     │ • Context Attributes             │
└──────────────────────┴──────────────────────────────────┘

┌─────────────────────────────────────────────────────────┐
│  ✅ TRANSFORMATION SUMMARY                              │
│  ┌────┬────┬────┬────┬────┬────┐                      │
│  │ 6  │ 0  │ 6  │ 13 │ 19 │ 6  │                      │
│  │Tot │Dir │Cal │Src │Xfm │New │                      │
│  └────┴────┴────┴────┴────┴────┘                      │
│  New Fields: [badge] [badge] [badge]                   │
└─────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────┐
│  ⭐ FIELD MAPPING DETAILS                               │
│  ID │ Field           │ Type │ Expression │ Value      │
│  48 │ displayName... │ Calc │ if ctx...  │ John (Ad..)│
│  49 │ userPriority   │ Calc │ if dept... │ HIGH       │
└─────────────────────────────────────────────────────────┘

┌──────────────────────┬──────────────────────────────────┐
│ 📄 SOURCE DATA       │ ✅ TRANSFORMED DATA              │
│ {                    │ {                                │
│   "userId": 1,       │   "userId": 1,                   │
│   "firstName": "..." │   "firstName": "..."             │
│   ...                │   ...                            │
│ }                    │   ✨ "newField": "value" ✨      │
│                      │ }                                │
└──────────────────────┴──────────────────────────────────┘
```

## Color Code

- 🔵 **Blue Badges** = Primary info (Total, User roles)
- 🟢 **Green Badges** = Success/Active (New fields, Status)
- 🟡 **Yellow Badges** = Calculated mappings
- ⚪ **Gray Badges** = Info badges (Regular roles)
- 🟦 **Cyan Badges** = Context roles
- 🟩 **Green Highlight** = New/modified fields

## Workflow

1. **SELECT** → Pick a user from dropdown
2. **CONFIGURE** → Choose schema & options  
3. **RUN** → Click "Run Dry Run Test"
4. **REVIEW** → Check transformation results
5. **COMPARE** → View source vs transformed data

## Key Information to Check

### User Context
✓ Does user have expected roles?  
✓ Is department/title correct?  
✓ Is user active?

### Field Mappings
✓ Which mappings executed?  
✓ Direct vs Calculated count?  
✓ Any mappings skipped?

### Calculated Values
✓ Does role-based logic work?  
✓ Are conditionals evaluating correctly?  
✓ Are new fields created?

### Data Comparison
✓ What fields were added?  
✓ What values changed?  
✓ Any unexpected results?

## Common Test Scenarios

| Scenario | Check Field | Expected |
|----------|-------------|----------|
| Admin user | `displayNameWithRole` | Has "(Admin)" |
| Engineering dept | `userPriority` | "HIGH" |
| Non-admin | `roleIndicator` | "REGULAR_USER" |
| Active user | `accessLevel` | "ACTIVE" |
| Any user | `fullProfile` | Name+Title+Dept |

## Troubleshooting

**No results?**  
→ Check if field mappings exist in database

**User not found?**  
→ Verify user ID in Users table

**Empty roles?**  
→ Assign roles to user first

**Connection error?**  
→ Ensure service running on port 5003

## Quick Commands

```bash
# Check service status
pgrep -f "UserManagementService" && echo "Running" || echo "Stopped"

# Load test mappings
docker exec -i inventorypoc-postgres psql -U postgres \
  -d inventorypoc_users < example_calculated_field_mappings.sql

# View test results in terminal (alternative)
./test_context_aware_dry_run.sh

# Check logs
tail -f /tmp/usermanagement-service.log
```

## API Shortcut

```bash
# Direct API call (bypass UI)
curl -X POST http://localhost:5003/FieldMappingTest/Preview \
  -H "Content-Type: application/json" \
  -d '{"userId": 1, "targetSchemaSubject": "user-changes-value"}' \
  | python3 -m json.tool
```

## Documentation Links

- 📖 **Full Guide**: [FIELD_MAPPING_TEST_UI_GUIDE.md](FIELD_MAPPING_TEST_UI_GUIDE.md)
- 🎨 **Visual Guide**: [FIELD_MAPPING_TEST_UI_VISUAL_GUIDE.html](FIELD_MAPPING_TEST_UI_VISUAL_GUIDE.html)
- 🔧 **Technical Docs**: [CONTEXT_AWARE_FIELD_TRANSFORMATIONS.md](CONTEXT_AWARE_FIELD_TRANSFORMATIONS.md)
- 📊 **Implementation**: [FIELD_MAPPING_UI_IMPLEMENTATION_SUMMARY.md](FIELD_MAPPING_UI_IMPLEMENTATION_SUMMARY.md)

---

**URL**: http://localhost:5003/FieldMappingTest  
**Status**: ✅ Ready to test  
**Safe**: ✅ No data modifications  
**Features**: ✅ Real-time preview with context
