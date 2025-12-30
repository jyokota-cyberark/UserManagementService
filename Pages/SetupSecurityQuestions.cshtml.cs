using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Services;
using System.Security.Claims;

namespace UserManagementService.Pages;

[Authorize]
public class SetupSecurityQuestionsModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IMfaService _mfaService;
    private readonly ILogger<SetupSecurityQuestionsModel> _logger;

    [BindProperty]
    public string? Question1 { get; set; }

    [BindProperty]
    public string? Answer1 { get; set; }

    [BindProperty]
    public string? Question2 { get; set; }

    [BindProperty]
    public string? Answer2 { get; set; }

    [BindProperty]
    public string? Question3 { get; set; }

    [BindProperty]
    public string? Answer3 { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public string UserEmail { get; set; } = string.Empty;

    public SetupSecurityQuestionsModel(
        ApplicationDbContext context,
        IMfaService mfaService,
        ILogger<SetupSecurityQuestionsModel> logger)
    {
        _context = context;
        _mfaService = mfaService;
        _logger = logger;
    }

    public async Task OnGetAsync()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            return;
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user != null)
        {
            UserEmail = user.Email;
        }
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            ErrorMessage = "User not found.";
            return Page();
        }

        if (string.IsNullOrEmpty(Question1) || string.IsNullOrEmpty(Answer1) ||
            string.IsNullOrEmpty(Question2) || string.IsNullOrEmpty(Answer2) ||
            string.IsNullOrEmpty(Question3) || string.IsNullOrEmpty(Answer3))
        {
            ErrorMessage = "All questions and answers are required.";
            return Page();
        }

        var questions = new List<SecurityQuestionSetup>
        {
            new SecurityQuestionSetup { QuestionType = Question1, Answer = Answer1 },
            new SecurityQuestionSetup { QuestionType = Question2, Answer = Answer2 },
            new SecurityQuestionSetup { QuestionType = Question3, Answer = Answer3 }
        };

        // Validate the setup
        if (!_mfaService.ValidateQuestionSetup(questions))
        {
            ErrorMessage = "Invalid security questions setup. Please ensure all questions are different and answers are non-empty.";
            return Page();
        }

        // Save the security questions
        var success = await _mfaService.SetupSecurityQuestionsAsync(userId, questions);
        if (!success)
        {
            ErrorMessage = "Failed to save security questions. Please try again.";
            return Page();
        }

        SuccessMessage = "Security questions set up successfully!";
        _logger.LogInformation("User {UserId} set up security questions", userId);

        // Redirect to return URL or dashboard
        if (!string.IsNullOrEmpty(ReturnUrl) && Uri.IsWellFormedUriString(ReturnUrl, UriKind.Absolute))
        {
            return Redirect(ReturnUrl);
        }

        return RedirectToPage("/Dashboard");
    }
}
