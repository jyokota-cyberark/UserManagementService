namespace UserManagementService.Models;

/// <summary>
/// Mode for policy evaluation
/// </summary>
public enum PolicyEvaluationMode
{
    /// <summary>
    /// Wait for policy evaluation to complete before continuing
    /// </summary>
    Synchronous,
    
    /// <summary>
    /// Queue policy evaluation for background processing
    /// </summary>
    Asynchronous
}

/// <summary>
/// Priority for policy evaluation jobs
/// </summary>
public enum JobPriority
{
    Low,
    Normal,
    High,
    Critical
}

/// <summary>
/// Scope of a change affecting users
/// </summary>
public enum ChangeScopeType
{
    /// <summary>
    /// Single user affected
    /// </summary>
    SingleUser,
    
    /// <summary>
    /// Small batch of users (2-100)
    /// </summary>
    Batch,
    
    /// <summary>
    /// Large number of users (100+)
    /// </summary>
    Bulk
}

/// <summary>
/// Result of policy evaluation
/// </summary>
public class PolicyEvaluationResult
{
    public bool Success { get; set; }
    public PolicyEvaluationMode Mode { get; set; }
    public string? EffectivePolicyJson { get; set; }
    public string? ErrorMessage { get; set; }
    public bool TimedOut { get; set; }
    public int DurationMs { get; set; }
    public string? CorrelationId { get; set; }
    public string? JobId { get; set; }
    public bool IsPending { get; set; }
    
    public static PolicyEvaluationResult SuccessResult(
        string policyJson, 
        int durationMs,
        PolicyEvaluationMode mode = PolicyEvaluationMode.Synchronous,
        string? correlationId = null) =>
        new() 
        { 
            Success = true,
            Mode = mode,
            EffectivePolicyJson = policyJson,
            DurationMs = durationMs,
            CorrelationId = correlationId
        };
    
    public static PolicyEvaluationResult FailureResult(
        string error,
        PolicyEvaluationMode mode = PolicyEvaluationMode.Synchronous) =>
        new() { Success = false, Mode = mode, ErrorMessage = error };
    
    public static PolicyEvaluationResult TimeoutResult() =>
        new() 
        { 
            Success = false, 
            Mode = PolicyEvaluationMode.Synchronous,
            TimedOut = true, 
            ErrorMessage = "Policy evaluation timeout" 
        };
}

/// <summary>
/// Scope of a change impacting users
/// </summary>
public class ChangeScope
{
    public int AffectedUserCount { get; set; }
    public int[] AffectedUserIds { get; set; } = Array.Empty<int>();
    public ChangeScopeType ScopeType { get; set; }
}

/// <summary>
/// Request to refresh user policy asynchronously
/// </summary>
public class PolicyRefreshRequest
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public string Status { get; set; } = "Pending";  // Pending, Processing, Completed, Failed
    public DateTime? ProcessedAt { get; set; }
    public string? ErrorMessage { get; set; }
}
