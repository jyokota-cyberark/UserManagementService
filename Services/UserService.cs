using System.Text.Json;
using UserManagementService.Data;
using UserManagementService.Models;
using TransformationEngine.Integration.Services;
using TransformationEngine.Integration.Models;
using Microsoft.EntityFrameworkCore;

namespace UserManagementService.Services;

/// <summary>
/// Service for managing users with integrated transformation support
/// </summary>
public interface IUserService
{
    Task<User> CreateUserAsync(User user);
    Task<User> UpdateUserAsync(User user);
    Task<User?> GetUserByIdAsync(int id);
    Task DeleteUserAsync(int id);
}

public class UserService : IUserService
{
    private readonly ApplicationDbContext _context;
    private readonly IIntegratedTransformationService _transformationService;
    private readonly IUserSyncService _userSyncService;
    private readonly ILogger<UserService> _logger;

    public UserService(
        ApplicationDbContext context,
        IIntegratedTransformationService transformationService,
        IUserSyncService userSyncService,
        ILogger<UserService> logger)
    {
        _context = context;
        _transformationService = transformationService;
        _userSyncService = userSyncService;
        _logger = logger;
    }

    public async Task<User> CreateUserAsync(User user)
    {
        user.CreatedDate = DateTime.UtcNow;
        user.UpdatedDate = DateTime.UtcNow;

        // Apply transformation
        await ApplyTransformationAsync(user, isNew: true);

        // Save to database
        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {UserId} created successfully", user.Id);

        // Sync user change
        await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Created"));

        return user;
    }

    public async Task<User> UpdateUserAsync(User user)
    {
        user.UpdatedDate = DateTime.UtcNow;

        // Apply transformation
        await ApplyTransformationAsync(user, isNew: false);

        // Update in database
        _context.Users.Update(user);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {UserId} updated successfully", user.Id);

        // Sync user change
        await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Updated"));

        return user;
    }

    public async Task<User?> GetUserByIdAsync(int id)
    {
        return await _context.Users.FindAsync(id);
    }

    public async Task DeleteUserAsync(int id)
    {
        var user = await _context.Users.FindAsync(id);
        if (user == null)
        {
            throw new InvalidOperationException($"User with ID {id} not found");
        }

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {UserId} deleted successfully", id);

        // Sync user deletion
        await _userSyncService.SyncUserChangeAsync(UserChangeEvent.FromUser(user, "Deleted"));
    }

    private async Task ApplyTransformationAsync(User user, bool isNew)
    {
        try
        {
            // Serialize user data to JSON (raw data)
            var userData = new
            {
                user.FirstName,
                user.LastName,
                user.Email,
                user.PhoneNumber,
                user.Department,
                user.JobTitle,
                user.Address,
                user.City,
                user.Country,
                user.DateOfBirth,
                user.Bio,
                user.IsActive
            };

            var rawData = JsonSerializer.Serialize(userData);
            user.RawData = rawData;

            // Get existing generated fields for re-transformation (if updating)
            string? generatedFields = isNew ? null : user.GeneratedFields;

            // Call transformation service
            var result = await _transformationService.TransformAsync(
                entityType: "User",
                entityId: user.Id,
                rawData: rawData,
                generatedFields: generatedFields
            );

            if (result.Success)
            {
                // Store transformation results
                user.TransformedData = result.TransformedData;
                user.GeneratedFields = result.GeneratedFields;
                user.LastTransformedAt = DateTime.UtcNow;
                user.TransformationMode = result.ModeUsed.ToString();

                _logger.LogInformation(
                    "Successfully transformed user {UserId} using mode {Mode} in {Duration}ms",
                    user.Id, result.ModeUsed, result.DurationMs);

                // Apply transformed data back to user entity if needed
                // (For now, we just store the JSON, but you could deserialize and apply changes)
            }
            else
            {
                _logger.LogWarning(
                    "Transformation failed for user {UserId}: {Error}. User will be saved without transformation.",
                    user.Id, result.ErrorMessage);

                // Store the raw data even if transformation failed
                user.TransformedData = rawData; // Use raw data as transformed
                user.GeneratedFields = null;
                user.LastTransformedAt = null;
                user.TransformationMode = null;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error during transformation for user {UserId}", user.Id);

            // Don't fail the entire operation if transformation fails
            // Just log and continue without transformation
            user.TransformedData = user.RawData;
            user.GeneratedFields = null;
            user.LastTransformedAt = null;
            user.TransformationMode = null;
        }
    }
}
