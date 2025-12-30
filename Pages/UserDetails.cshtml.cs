using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class UserDetailsModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly IUserSyncService _userSyncService;
    private readonly ILogger<UserDetailsModel> _logger;

    public UserDetailsModel(
        ApplicationDbContext context,
        IUserSyncService userSyncService,
        ILogger<UserDetailsModel> logger)
    {
        _context = context;
        _userSyncService = userSyncService;
        _logger = logger;
    }

    public new User? User { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        User = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);

        if (User == null)
        {
            return NotFound();
        }

        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var user = await _context.Users.FindAsync(id);

        if (user == null)
        {
            return NotFound();
        }

        try
        {
            _context.Users.Remove(user);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Deleted user: {UserId} - {UserName}", user.Id, user.FullName);

            // Sync user change using configured strategy
            try
            {
                await _userSyncService.SyncUserChangeAsync(new UserChangeEvent
                {
                    UserId = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Email = user.Email,
                    Department = user.Department,
                    JobTitle = user.JobTitle,
                    IsActive = user.IsActive,
                    EventType = "Deleted",
                    EventTimestamp = DateTime.UtcNow
                });
                _logger.LogInformation("Synced user deletion event: {UserId}", user.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to sync user deletion event: {UserId}", user.Id);
                // Continue anyway - main operation succeeded
            }

            TempData["SuccessMessage"] = $"User '{user.FullName}' has been deleted successfully!";
            return RedirectToPage("/Users");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting user: {UserId}", id);
            TempData["ErrorMessage"] = "An error occurred while deleting the user. Please try again.";
            return RedirectToPage("/UserDetails", new { id });
        }
    }

    public int CalculateAge(DateTime dateOfBirth)
    {
        var today = DateTime.Today;
        var age = today.Year - dateOfBirth.Year;
        if (dateOfBirth.Date > today.AddYears(-age)) age--;
        return age;
    }
}
