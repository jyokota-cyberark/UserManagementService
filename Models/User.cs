using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using EntityContracts;

namespace UserManagementService.Models;

public class User : IEntity
{
    [Key]
    [Description("Unique identifier for the user")]
    public int Id { get; set; }
    
    // IEntity requirement - map to existing Id
    [NotMapped]
    [JsonIgnore]
    Guid IEntity.Id
    {
        get => Guid.Parse($"00000000-0000-0000-0000-{Id:D12}");
        set { } // Read-only for mapping purposes
    }
    
    [Required]
    [StringLength(100)]
    [Description("User's first name")]
    public string FirstName { get; set; } = string.Empty;
    
    [Required]
    [StringLength(100)]
    [Description("User's last name")]
    public string LastName { get; set; } = string.Empty;
    
    [Required]
    [StringLength(100)]
    [RegularExpression(@"^[a-z0-9._-]+$", ErrorMessage = "Username must be lowercase alphanumeric and can only contain '.', '_', or '-' characters")]
    [Description("Unique username for login (lowercase alphanumeric with '.', '_', or '-')")]
    public string Username { get; set; } = string.Empty;
    
    [Required]
    [EmailAddress]
    [StringLength(255)]
    [Description("User's email address for contact and notifications")]
    public string Email { get; set; } = string.Empty;
    
    [Phone]
    [StringLength(20)]
    [Description("User's phone number")]
    public string? PhoneNumber { get; set; }
    
    [StringLength(200)]
    [Description("User's department or organizational unit")]
    public string? Department { get; set; }
    
    [StringLength(200)]
    [Description("User's job title or position")]
    public string? JobTitle { get; set; }
    
    [StringLength(500)]
    [Description("User's street address")]
    public string? Address { get; set; }
    
    [StringLength(100)]
    [Description("City or municipality")]
    public string? City { get; set; }
    
    [StringLength(100)]
    [Description("Country of residence")]
    public string? Country { get; set; }
    
    [Description("User's date of birth")]
    public DateTime DateOfBirth { get; set; }
    
    [Description("Date and time when the user was created")]
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    
    [Description("Date and time of the last update")]
    public DateTime UpdatedDate { get; set; } = DateTime.UtcNow;
    
    [Description("Indicates whether the user account is active")]
    public bool IsActive { get; set; } = true;
    
    // IEntity requirements - map to existing properties
    [NotMapped]
    [JsonIgnore]
    DateTime IEntity.CreatedAt
    {
        get => CreatedDate;
        set => CreatedDate = value;
    }
    
    [NotMapped]
    [JsonIgnore]
    DateTime IEntity.UpdatedAt
    {
        get => UpdatedDate;
        set => UpdatedDate = value;
    }
    
    [NotMapped]
    [JsonPropertyName("entityType")]
    public string EntityType => EntityTypes.User;
    
    [StringLength(1000)]
    [Description("User's biography or personal description")]
    public string? Bio { get; set; }

    public string FullName => $"{FirstName} {LastName}";

    // Transformation tracking fields
    [Column(TypeName = "text")]
    [Description("Original raw data before transformation")]
    public string? RawData { get; set; }

    [Column(TypeName = "text")]
    [Description("Data after transformation processing")]
    public string? TransformedData { get; set; }

    [Column(TypeName = "text")]
    [Description("Fields generated during transformation")]
    public string? GeneratedFields { get; set; }

    [Description("Timestamp of the last transformation")]
    public DateTime? LastTransformedAt { get; set; }

    [StringLength(20)]
    [Description("Transformation processing mode")]
    public string? TransformationMode { get; set; }
    
    // Policy evaluation tracking fields
    [Column(TypeName = "text")]
    [Description("Effective policy JSON containing calculated permissions")]
    public string? EffectivePolicy { get; set; }
    
    [Description("Timestamp when policy was last calculated")]
    public DateTime? PolicyCalculatedAt { get; set; }
    
    [StringLength(100)]
    [Description("Correlation ID for async policy evaluation")]
    public string? PolicyCorrelationId { get; set; }

    // Authentication properties
    [StringLength(500)]
    [Description("Hashed password for authentication")]
    public string? PasswordHash { get; set; }

    [StringLength(100)]
    [Description("Security stamp for token generation")]
    public string? SecurityStamp { get; set; }

    [Description("Whether account lockout is enabled")]
    public bool LockoutEnabled { get; set; } = true;

    [Description("Whether multi-factor authentication is required")]
    public bool MfaEnabled { get; set; } = false;

    [Description("Whether email has been confirmed")]
    public bool EmailConfirmed { get; set; } = false;

    [Description("Date and time when account lockout expires")]
    public DateTime? LockoutEnd { get; set; }

    [Description("Number of failed login attempts")]
    public int AccessFailedCount { get; set; } = 0;

    // Navigation properties
    public virtual ICollection<UserSecurityQuestion> SecurityQuestions { get; set; } = new List<UserSecurityQuestion>();
    public virtual ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public virtual ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
}
