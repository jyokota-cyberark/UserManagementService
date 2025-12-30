using Microsoft.AspNetCore.Mvc.RazorPages;

namespace UserManagementService.Pages;

public class FieldMappingsModel : PageModel
{
    private readonly ILogger<FieldMappingsModel> _logger;

    public FieldMappingsModel(ILogger<FieldMappingsModel> logger)
    {
        _logger = logger;
    }

    public void OnGet()
    {
        // Page loads with entity types and schemas fetched via JavaScript API call
    }
}
