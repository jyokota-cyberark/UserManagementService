using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;
using TransformationEngine.Integration.Models;

namespace UserManagementService.Pages;

public class TransformationHistoryModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<TransformationHistoryModel> _logger;

    public List<TransformationHistory> RecentHistory { get; set; } = new();
    public int TotalCount { get; set; }
    public Dictionary<string, int> Statistics { get; set; } = new();

    public TransformationHistoryModel(ApplicationDbContext context, ILogger<TransformationHistoryModel> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task OnGetAsync()
    {
        try
        {
            // Get recent transformation history
            RecentHistory = await _context.TransformationHistory
                .OrderByDescending(h => h.CreatedAt)
                .Take(100)
                .ToListAsync();

            TotalCount = await _context.TransformationHistory.CountAsync();

            // Calculate statistics
            var allHistory = await _context.TransformationHistory.ToListAsync();
            Statistics = new Dictionary<string, int>
            {
                ["Total"] = allHistory.Count,
                ["Success"] = allHistory.Count(h => h.Success),
                ["Failed"] = allHistory.Count(h => !h.Success),
                ["FieldMapping"] = allHistory.Count(h => h.Mode == "FieldMapping"),
                ["Sidecar"] = allHistory.Count(h => h.Mode == "Sidecar"),
                ["User"] = allHistory.Count(h => h.EntityType == "User")
            };

            _logger.LogInformation("Loaded {Count} transformation history records", RecentHistory.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading transformation history");
        }
    }
}
