using TransformationEngine.Integration.Data;
using TransformationEngine.Integration.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace UserManagementService.Data;

/// <summary>
/// Seeder for transformation rules
/// </summary>
public static class TransformationRuleSeeder
{
    /// <summary>
    /// Seed sample transformation rules for User entity
    /// </summary>
    public static async Task SeedUserTransformationRulesAsync(
        TransformationIntegrationDbContext context,
        ILogger logger)
    {
        try
        {
            // Check if rules already exist
            var existingRules = await context.TransformationRules
                .Where(r => r.EntityType == "User")
                .CountAsync();

            if (existingRules > 0)
            {
                logger.LogInformation("Transformation rules for User entity already exist. Skipping seed.");
                return;
            }

            logger.LogInformation("Seeding transformation rules for User entity...");

            var rules = new List<TransformationRule>
            {
                // Rule 1: Normalize Email to lowercase
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Normalize Email",
                    RuleType = "Format",
                    Configuration = "{\"fieldName\":\"Email\",\"format\":\"lowercase\"}",
                    Priority = 100,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 2: Generate Full Name
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Generate Full Name",
                    RuleType = "Custom",
                    Configuration = "{\"script\":\"return (data.FirstName || '') + ' ' + (data.LastName || '');\",\"fieldName\":\"FullName\"}",
                    Priority = 200,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 3: Format Phone Number
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Format Phone Number",
                    RuleType = "RegexReplace",
                    Configuration = "{\"fieldName\":\"PhoneNumber\",\"sourcePattern\":\"(\\\\d{3})(\\\\d{3})(\\\\d{4})\",\"targetPattern\":\"($1) $2-$3\"}",
                    Priority = 150,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 4: Standardize Country
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Standardize Country",
                    RuleType = "Lookup",
                    Configuration = "{\"fieldName\":\"Country\",\"lookupTable\":{\"US\":\"United States\",\"CA\":\"Canada\",\"UK\":\"United Kingdom\",\"AU\":\"Australia\"}}",
                    Priority = 120,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 5: Calculate Age from DateOfBirth
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Calculate Age",
                    RuleType = "Custom",
                    Configuration = "{\"script\":\"if (!data.DateOfBirth) return null; var today = new Date(); var birthDate = new Date(data.DateOfBirth); var age = today.getFullYear() - birthDate.getFullYear(); var m = today.getMonth() - birthDate.getMonth(); if (m < 0 || (m === 0 && today.getDate() < birthDate.getDate())) { age--; } return age;\",\"fieldName\":\"Age\"}",
                    Priority = 250,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 6: Mask Email for Display
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Mask Email for Display",
                    RuleType = "Custom",
                    Configuration = "{\"script\":\"if (!data.Email) return null; var parts = data.Email.split('@'); if (parts.length !== 2) return data.Email; var username = parts[0]; var domain = parts[1]; var maskedUsername = username.length > 2 ? username[0] + '***' + username[username.length - 1] : username; return maskedUsername + '@' + domain;\",\"fieldName\":\"MaskedEmail\"}",
                    Priority = 300,
                    IsActive = false, // Disabled by default
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 7: Expand Department Code
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Expand Department Code",
                    RuleType = "Lookup",
                    Configuration = "{\"fieldName\":\"Department\",\"lookupTable\":{\"HR\":\"Human Resources\",\"ENG\":\"Engineering\",\"SALES\":\"Sales\",\"MKT\":\"Marketing\",\"FIN\":\"Finance\",\"IT\":\"Information Technology\"}}",
                    Priority = 130,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                },

                // Rule 8: Trim Whitespace from all string fields
                new TransformationRule
                {
                    EntityType = "User",
                    RuleName = "Trim Whitespace",
                    RuleType = "Format",
                    Configuration = "{\"fieldName\":\"*\",\"format\":\"trim\"}",
                    Priority = 50, // Run early
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }
            };

            await context.TransformationRules.AddRangeAsync(rules);
            await context.SaveChangesAsync();

            logger.LogInformation("Successfully seeded {Count} transformation rules for User entity", rules.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error seeding transformation rules");
            throw;
        }
    }
}

