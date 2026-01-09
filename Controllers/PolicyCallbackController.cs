using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Controllers;

[ApiController]
[Route("api/policy-callback")]
public class PolicyCallbackController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IFieldMappingService _fieldMappingService;
    private readonly IDynamicEventBuilder _dynamicEventBuilder;
    private readonly IConfigurableKafkaProducerService _kafkaProducer;
    private readonly ILogger<PolicyCallbackController> _logger;

    public PolicyCallbackController(
        ApplicationDbContext context,
        IFieldMappingService fieldMappingService,
        IDynamicEventBuilder dynamicEventBuilder,
        IConfigurableKafkaProducerService kafkaProducer,
        ILogger<PolicyCallbackController> logger)
    {
        _context = context;
        _fieldMappingService = fieldMappingService;
        _dynamicEventBuilder = dynamicEventBuilder;
        _kafkaProducer = kafkaProducer;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> PolicyEvaluationComplete([FromBody] PolicyCallbackRequest request)
    {
        try
        {
            _logger.LogInformation(
                "Received policy evaluation callback for correlation {CorrelationId}, userId {UserId}",
                request.CorrelationId, request.UserId);

            // Find user by correlation ID
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.PolicyCorrelationId == request.CorrelationId);

            if (user == null)
            {
                _logger.LogWarning(
                    "User not found for correlation {CorrelationId}",
                    request.CorrelationId);
                return NotFound(new { error = "User not found for correlation ID" });
            }

            // Update user with effective policy
            user.EffectivePolicy = request.EffectivePolicyJson;
            user.PolicyCalculatedAt = DateTime.UtcNow;
            user.UpdatedDate = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Updated user {UserId} with effective policy from callback",
                user.Id);

            // Re-publish complete user event to Kafka with policy data
            await RepublishUserEventAsync(user);

            return Ok(new
            {
                message = "Policy callback processed successfully",
                userId = user.Id,
                correlationId = request.CorrelationId
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Error processing policy callback for correlation {CorrelationId}",
                request.CorrelationId);
            return StatusCode(500, new { error = "Failed to process callback" });
        }
    }

    private async Task RepublishUserEventAsync(User user)
    {
        try
        {
            // Build complete source data with policy
            var sourceData = await _fieldMappingService.BuildCompleteSourceDataAsync(
                user,
                user.GeneratedFields,
                user.EffectivePolicy);

            // Get active field mappings
            var mappings = await _context.FieldMappings
                .Where(m => m.EntityType == "User" && m.IsActive)
                .OrderBy(m => m.Priority)
                .ToListAsync();

            Dictionary<string, object?> targetData;

            if (mappings.Any())
            {
                // Apply field mappings
                targetData = await _fieldMappingService.ApplyMappingsAsync(sourceData, mappings);
                
                _logger.LogInformation(
                    "Applied {MappingCount} field mappings for user {UserId} re-publication",
                    mappings.Count, user.Id);
            }
            else
            {
                // No mappings, use source data as-is
                targetData = sourceData;
                
                _logger.LogWarning(
                    "No field mappings found for User entity, using source data for republication");
            }

            // Build dynamic event
            var dynamicEvent = await _dynamicEventBuilder.BuildEventAsync(
                entityType: "User",
                entityId: user.Id.ToString(),
                eventType: "PolicyUpdated",
                data: targetData,
                targetSchemaSubject: "user-entity-value",
                metadata: new Dictionary<string, string>
                {
                    { "policyStatus", "completed" },
                    { "policyCalculatedAt", user.PolicyCalculatedAt?.ToString("O") ?? "" },
                    { "transformationMode", !string.IsNullOrEmpty(user.GeneratedFields) ? "applied" : "none" }
                });

            // Publish to Kafka
            await _kafkaProducer.PublishDynamicEventAsync(dynamicEvent);

            _logger.LogInformation(
                "Re-published complete user event to Kafka for user {UserId} with policy data",
                user.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Error re-publishing user event for user {UserId} after policy callback",
                user.Id);
            // Don't throw - callback was processed, publication is secondary
        }
    }
}

public class PolicyCallbackRequest
{
    public string CorrelationId { get; set; } = "";
    public int UserId { get; set; }
    public string EffectivePolicyJson { get; set; } = "";
    public string? JobId { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}
