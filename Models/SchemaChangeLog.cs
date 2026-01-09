namespace UserManagementService.Models;

public class SchemaChangeLog
{
    public int Id { get; set; }
    public string SchemaSubject { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;  // ADD_FIELDS, UPDATE_FIELD, REMOVE_FIELD
    public string AffectedFields { get; set; } = string.Empty;  // JSON array
    public string ModifiedBy { get; set; } = string.Empty;
    public string? PreviousVersion { get; set; }
    public string? NewVersion { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
