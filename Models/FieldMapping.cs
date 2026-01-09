using System.ComponentModel.DataAnnotations;
using TransformationEngine.Integration.Models;

namespace UserManagementService.Models;

public class FieldMapping
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(50)]
    public string EntityType { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string TargetSchemaSubject { get; set; } = string.Empty;  // Kafka schema registry subject

    [StringLength(100)]
    public string? SourceFieldName { get; set; }  // Nullable for calculated fields

    [Required]
    [StringLength(100)]
    public string TargetFieldName { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MappingType { get; set; } = "direct";  // 'direct', 'rule', 'calculated'

    public int? TransformationRuleId { get; set; }

    public bool IsDefault { get; set; } = false;

    public string? CustomExpression { get; set; }

    public int Priority { get; set; } = 0;

    public bool IsActive { get; set; } = true;

    public bool IsCommitted { get; set; } = false;  // Whether this mapping has been committed to Kafka schema

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public DateTime? CommittedAt { get; set; }  // When the mapping was committed to Kafka

    public string? CommittedBy { get; set; }  // Who committed the mapping to Kafka

    // Navigation properties
    public virtual TransformationRule? TransformationRule { get; set; }
}

public static class MappingTypes
{
    public const string Direct = "direct";
    public const string Rule = "rule";
    public const string Calculated = "calculated";
}

// DTOs
public class FieldMappingDto
{
    public int Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public string? SourceFieldName { get; set; }
    public string TargetFieldName { get; set; } = string.Empty;
    public string MappingType { get; set; } = string.Empty;
    public int? TransformationRuleId { get; set; }
    public string? TransformationRuleName { get; set; }
    public string? TransformationRuleType { get; set; }
    public bool IsDefault { get; set; }
    public string? CustomExpression { get; set; }
    public int Priority { get; set; }
    public bool IsActive { get; set; }
    public bool IsCommitted { get; set; }
    public string Status { get; set; } = "default";  // 'default', 'custom', 'inactive'
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? CommittedAt { get; set; }
    public string? CommittedBy { get; set; }
}

public class CreateFieldMappingRequest
{
    [Required]
    public string EntityType { get; set; } = string.Empty;

    [Required]
    public string TargetSchemaSubject { get; set; } = string.Empty;

    public string? SourceFieldName { get; set; }

    [Required]
    public string TargetFieldName { get; set; } = string.Empty;

    [Required]
    public string MappingType { get; set; } = MappingTypes.Direct;

    public int? TransformationRuleId { get; set; }

    public string? CustomExpression { get; set; }

    public int Priority { get; set; } = 0;

    public bool IsActive { get; set; } = true;
}

public class UpdateFieldMappingRequest
{
    public string? SourceFieldName { get; set; }

    public string? TargetFieldName { get; set; }

    public string? MappingType { get; set; }

    public int? TransformationRuleId { get; set; }

    public string? CustomExpression { get; set; }

    public int? Priority { get; set; }

    public bool? IsActive { get; set; }
}

public class AutoMapRequest
{
    public List<SchemaFieldInfo> SourceSchema { get; set; } = new();
    public List<SchemaFieldInfo> TargetSchema { get; set; } = new();
}

public class SchemaFieldInfo
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public bool Required { get; set; }
    public int? MaxLength { get; set; }
    public string? Description { get; set; }
}
