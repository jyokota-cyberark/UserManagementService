using UserManagementService.Data;
using UserManagementService.Models;
using Microsoft.EntityFrameworkCore;

namespace UserManagementService.Services;

public interface ISyncHistoryService
{
    Task LogSyncAsync(
        string syncType, 
        string? description = null, 
        int? userId = null, 
        string? userName = null, 
        int recordsAffected = 1, 
        string status = "Success", 
        string? errorMessage = null);
    
    Task<List<SyncHistory>> GetRecentHistoryAsync(int count = 30);
    Task<int> ClearAllAsync();
}

public class SyncHistoryService : ISyncHistoryService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<SyncHistoryService> _logger;

    public SyncHistoryService(ApplicationDbContext context, ILogger<SyncHistoryService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task LogSyncAsync(
        string syncType, 
        string? description = null, 
        int? userId = null, 
        string? userName = null, 
        int recordsAffected = 1, 
        string status = "Success", 
        string? errorMessage = null)
    {
        try
        {
            var syncHistory = new SyncHistory
            {
                SyncType = syncType,
                Description = description,
                UserId = userId,
                UserName = userName,
                RecordsAffected = recordsAffected,
                Timestamp = DateTime.UtcNow,
                Status = status,
                ErrorMessage = errorMessage
            };

            _context.SyncHistory.Add(syncHistory);
            await _context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Log but don't throw - sync history logging shouldn't break the main operation
            _logger.LogError(ex, "Failed to log sync history for {SyncType}", syncType);
        }
    }

    public async Task<List<SyncHistory>> GetRecentHistoryAsync(int count = 30)
    {
        try
        {
            return await _context.SyncHistory
                .OrderByDescending(sh => sh.Timestamp)
                .Take(count)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve sync history");
            return new List<SyncHistory>();
        }
    }

    public async Task<int> ClearAllAsync()
    {
        try
        {
            var count = await _context.SyncHistory.CountAsync();
            _context.SyncHistory.RemoveRange(_context.SyncHistory);
            await _context.SaveChangesAsync();
            
            _logger.LogInformation("Cleared {Count} sync history entries", count);
            return count;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to clear sync history");
            throw;
        }
    }
}
