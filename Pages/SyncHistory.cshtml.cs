using Microsoft.AspNetCore.Mvc.RazorPages;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Pages;

public class SyncHistoryModel : PageModel
{
    private readonly ISyncHistoryService _syncHistoryService;
    private readonly ILogger<SyncHistoryModel> _logger;

    public List<SyncHistory> RecentHistory { get; set; } = new();

    public SyncHistoryModel(ISyncHistoryService syncHistoryService, ILogger<SyncHistoryModel> logger)
    {
        _syncHistoryService = syncHistoryService;
        _logger = logger;
    }

    public async Task OnGetAsync()
    {
        try
        {
            RecentHistory = await _syncHistoryService.GetRecentHistoryAsync(50);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading sync history");
        }
    }
}
