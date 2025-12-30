using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class EditUserModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IUserService _userService;
    private readonly ILogger<EditUserModel> _logger;

    public EditUserModel(
        ApplicationDbContext context,
        IUserService userService,
        ILogger<EditUserModel> logger)
    {
        _context = context;
        _userService = userService;
        _logger = logger;
    }

    [BindProperty]
    public new User User { get; set; } = new User();

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);

        if (user == null)
        {
            return NotFound();
        }

        User = user;
        return Page();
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
            await _userService.UpdateUserAsync(User);
            
            _logger.LogInformation("Updated user: {UserId} - {UserName}", User.Id, User.FullName);

            TempData["SuccessMessage"] = $"User '{User.FullName}' has been updated successfully!";
            return RedirectToPage("/UserDetails", new { id = User.Id });
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!UserExists(User.Id))
            {
                return NotFound();
            }
            else
            {
                throw;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating user: {UserId}", User.Id);
            ModelState.AddModelError(string.Empty, "An error occurred while updating the user. Please try again.");
            return Page();
        }
    }

    private bool UserExists(int id)
    {
        return _context.Users.Any(e => e.Id == id);
    }
}
