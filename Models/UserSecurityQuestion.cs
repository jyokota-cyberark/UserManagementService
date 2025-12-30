using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Models;

public class UserSecurityQuestion
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    [StringLength(50)]
    public string QuestionType { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string AnswerHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    // Navigation property
    public virtual User User { get; set; } = null!;
}

public static class SecurityQuestionTypes
{
    public const string ChildhoodPet = "ChildhoodPet";
    public const string MotherMaidenName = "MotherMaidenName";
    public const string FirstSchool = "FirstSchool";
    public const string FavoriteTeacher = "FavoriteTeacher";
    public const string BirthCity = "BirthCity";

    public static readonly string[] AllQuestions = new[]
    {
        ChildhoodPet,
        MotherMaidenName,
        FirstSchool,
        FavoriteTeacher,
        BirthCity
    };

    public static readonly Dictionary<string, string> QuestionTexts = new()
    {
        { ChildhoodPet, "What was the name of your childhood pet?" },
        { MotherMaidenName, "What is your mother's maiden name?" },
        { FirstSchool, "What was the name of your first school?" },
        { FavoriteTeacher, "What was the name of your favorite teacher?" },
        { BirthCity, "In what city were you born?" }
    };
}
