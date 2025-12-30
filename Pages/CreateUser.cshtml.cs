using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class CreateUserModel : PageModel
{
    private readonly IUserService _userService;
    private readonly ILogger<CreateUserModel> _logger;

    public CreateUserModel(
        IUserService userService,
        ILogger<CreateUserModel> logger)
    {
        _userService = userService;
        _logger = logger;
    }

    [BindProperty]
    public new User User { get; set; } = new User();

    public void OnGet()
    {
        // Initialize with default values
        User.DateOfBirth = DateTime.Today.AddYears(-25);
        User.CreatedDate = DateTime.UtcNow;
        User.IsActive = true;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            // Use UserService which handles transformation and sync
            var createdUser = await _userService.CreateUserAsync(User);

            _logger.LogInformation("Created new user: {UserId} - {UserName}", createdUser.Id, createdUser.FullName);

            TempData["SuccessMessage"] = $"User '{createdUser.FullName}' has been created successfully!";
            return RedirectToPage("/UserDetails", new { id = createdUser.Id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating user");
            ModelState.AddModelError(string.Empty, "An error occurred while creating the user. Please try again.");
            return Page();
        }
    }
}
