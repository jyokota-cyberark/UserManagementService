namespace UserManagementService.Models;

/// <summary>
/// Request to preview field mappings for a user
/// </summary>
public record PreviewFieldMappingRequest
{
    public int UserId { get; set; }
    public string TargetSchemaSubject { get; set; } = string.Empty;
    public bool ActiveOnly { get; set; } = true;
}

/// <summary>
/// Result of field mapping preview
/// </summary>
public record PreviewFieldMappingResult
{
    public UserPreviewInfo User { get; set; } = new();
    public EvaluationContextPreview Context { get; set; } = new();
    public Dictionary<string, object?> SourceData { get; set; } = new();
    public Dictionary<string, object?> TransformedData { get; set; } = new();
    public List<FieldMappingDetail> MappingDetails { get; set; } = new();
    public PreviewSummary Summary { get; set; } = new();
}

/// <summary>
/// User information for preview
/// </summary>
public record UserPreviewInfo
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public List<string> Roles { get; set; } = new();
}

/// <summary>
/// Evaluation context information for preview
/// </summary>
public record EvaluationContextPreview
{
    public int PrincipalId { get; set; }
    public string PrincipalType { get; set; } = string.Empty;
    public List<string> RoleNames { get; set; } = new();
    public Dictionary<string, object> Attributes { get; set; } = new();
}

/// <summary>
/// Details of an individual field mapping transformation
/// </summary>
public record FieldMappingDetail
{
    public int MappingId { get; set; }
    public string TargetField { get; set; } = string.Empty;
    public string MappingType { get; set; } = string.Empty;
    public string? SourceField { get; set; }
    public string? SourceValue { get; set; }
    public string? Expression { get; set; }
    public string? CalculatedValue { get; set; }
    public string? EvaluationNotes { get; set; }
}

/// <summary>
/// Summary of field mapping transformations
/// </summary>
public record PreviewSummary
{
    public int TotalMappings { get; set; }
    public int DirectMappings { get; set; }
    public int CalculatedMappings { get; set; }
    public int SourceFieldCount { get; set; }
    public int TransformedFieldCount { get; set; }
    public List<string> NewFieldsAdded { get; set; } = new();
}
