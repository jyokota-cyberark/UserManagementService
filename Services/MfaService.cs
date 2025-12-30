using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;

namespace UserManagementService.Services;

public interface IMfaService
{
    Task<bool> SetupSecurityQuestionsAsync(int userId, List<SecurityQuestionSetup> questions);
    Task<bool> VerifySecurityAnswersAsync(int userId, List<SecurityQuestionAnswer> answers);
    Task<List<string>> GetUserQuestionTypesAsync(int userId);
    bool ValidateQuestionSetup(List<SecurityQuestionSetup> questions);
}

public class MfaService : IMfaService
{
    private readonly ApplicationDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly ILogger<MfaService> _logger;

    public MfaService(
        ApplicationDbContext context,
        IPasswordService passwordService,
        ILogger<MfaService> logger)
    {
        _context = context;
        _passwordService = passwordService;
        _logger = logger;
    }

    public bool ValidateQuestionSetup(List<SecurityQuestionSetup> questions)
    {
        // Must provide exactly 3 questions
        if (questions.Count != 3)
        {
            return false;
        }

        // All questions must be from valid question types
        var validTypes = SecurityQuestionTypes.AllQuestions;
        if (questions.Any(q => !validTypes.Contains(q.QuestionType)))
        {
            return false;
        }

        // All questions must be unique
        var uniqueTypes = questions.Select(q => q.QuestionType).Distinct().Count();
        if (uniqueTypes != 3)
        {
            return false;
        }

        // All answers must be non-empty
        if (questions.Any(q => string.IsNullOrWhiteSpace(q.Answer)))
        {
            return false;
        }

        return true;
    }

    public async Task<bool> SetupSecurityQuestionsAsync(int userId, List<SecurityQuestionSetup> questions)
    {
        if (!ValidateQuestionSetup(questions))
        {
            _logger.LogWarning("Invalid security question setup for user {UserId}", userId);
            return false;
        }

        try
        {
            // Remove existing security questions
            var existingQuestions = await _context.UserSecurityQuestions
                .Where(q => q.UserId == userId)
                .ToListAsync();

            _context.UserSecurityQuestions.RemoveRange(existingQuestions);

            // Add new security questions
            foreach (var question in questions)
            {
                var securityQuestion = new UserSecurityQuestion
                {
                    UserId = userId,
                    QuestionType = question.QuestionType,
                    AnswerHash = _passwordService.HashPassword(question.Answer.Trim().ToLowerInvariant()),
                    CreatedAt = DateTime.UtcNow
                };

                _context.UserSecurityQuestions.Add(securityQuestion);
            }

            await _context.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting up security questions for user {UserId}", userId);
            return false;
        }
    }

    public async Task<bool> VerifySecurityAnswersAsync(int userId, List<SecurityQuestionAnswer> answers)
    {
        if (answers == null || answers.Count != 3)
        {
            return false;
        }

        try
        {
            var userQuestions = await _context.UserSecurityQuestions
                .Where(q => q.UserId == userId)
                .ToListAsync();

            if (userQuestions.Count != 3)
            {
                _logger.LogWarning("User {UserId} does not have 3 security questions set up", userId);
                return false;
            }

            // Verify all 3 answers match
            foreach (var answer in answers)
            {
                var question = userQuestions.FirstOrDefault(q => q.QuestionType == answer.QuestionType);
                if (question == null)
                {
                    _logger.LogWarning("Question type {QuestionType} not found for user {UserId}", answer.QuestionType, userId);
                    return false;
                }

                if (!_passwordService.VerifyPassword(answer.Answer.Trim().ToLowerInvariant(), question.AnswerHash))
                {
                    _logger.LogWarning("Incorrect answer for question type {QuestionType} for user {UserId}", answer.QuestionType, userId);
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error verifying security answers for user {UserId}", userId);
            return false;
        }
    }

    public async Task<List<string>> GetUserQuestionTypesAsync(int userId)
    {
        return await _context.UserSecurityQuestions
            .Where(q => q.UserId == userId)
            .Select(q => q.QuestionType)
            .ToListAsync();
    }
}

public class SecurityQuestionSetup
{
    public string QuestionType { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
}

public class SecurityQuestionAnswer
{
    public string QuestionType { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
}
