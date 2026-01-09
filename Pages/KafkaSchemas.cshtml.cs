using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using System.Net.Http;

namespace UserManagementService.Pages;

[Authorize(Roles = "Administrators")]
public class KafkaSchemasModel : PageModel
{
    private readonly ILogger<KafkaSchemasModel> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public KafkaSchemasModel(
        ILogger<KafkaSchemasModel> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public void OnGet()
    {
        _logger.LogInformation("User {User} accessed Kafka Schema Browser", User.Identity?.Name ?? "Unknown");
    }

    public async Task<IActionResult> OnGetSubjectsAsync()
    {
        try
        {
            var schemaRegistryUrl = _configuration["SchemaRegistry:Url"] ?? "http://localhost:8085";
            var client = _httpClientFactory.CreateClient();
            var response = await client.GetAsync($"{schemaRegistryUrl}/subjects");

            if (!response.IsSuccessStatusCode)
                return StatusCode((int)response.StatusCode, "Failed to fetch subjects");

            var content = await response.Content.ReadAsStringAsync();
            return Content(content, "application/json");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching subjects from Schema Registry");
            return StatusCode(500, new { error = ex.Message });
        }
    }

    public async Task<IActionResult> OnGetSchemaAsync(string subject)
    {
        try
        {
            if (string.IsNullOrEmpty(subject))
                return BadRequest("Subject is required");

            var schemaRegistryUrl = _configuration["SchemaRegistry:Url"] ?? "http://localhost:8085";
            var client = _httpClientFactory.CreateClient();

            // Get versions
            var versionsResponse = await client.GetAsync($"{schemaRegistryUrl}/subjects/{subject}/versions");
            if (!versionsResponse.IsSuccessStatusCode)
                return StatusCode((int)versionsResponse.StatusCode, "Failed to fetch versions");

            var versionsContent = await versionsResponse.Content.ReadAsStringAsync();

            // Get latest schema
            var latestResponse = await client.GetAsync($"{schemaRegistryUrl}/subjects/{subject}/versions/latest");
            if (!latestResponse.IsSuccessStatusCode)
                return StatusCode((int)latestResponse.StatusCode, "Failed to fetch latest schema");

            var schemaContent = await latestResponse.Content.ReadAsStringAsync();

            return Content(System.Text.Json.JsonSerializer.Serialize(new { versions = versionsContent, schema = schemaContent }), "application/json");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching schema for subject {Subject}", subject);
            return StatusCode(500, new { error = ex.Message });
        }
    }
}
