using TransformationEngine.Integration.Models;

namespace UserManagementService.Data;

/// <summary>
/// Sample transformation rules for User entity
/// </summary>
public static class SampleTransformationRules
{
    public static List<TransformationRule> GetSampleRules()
    {
        return new List<TransformationRule>
        {
            // Rule 1: Normalize email to lowercase
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Normalize Email",
                RuleType = "Custom",
                Configuration = @"{
                    ""script"": ""return field?.toLowerCase();"",
                    ""fieldName"": ""Email""
                }",
                Priority = 100,
                IsActive = true
            },

            // Rule 2: Format full name
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Generate Full Name",
                RuleType = "Custom",
                Configuration = @"{
                    ""script"": ""return (data.FirstName || '') + ' ' + (data.LastName || '');"",
                    ""fieldName"": ""FullName""
                }",
                Priority = 90,
                IsActive = true
            },

            // Rule 3: Normalize phone number format
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Format Phone Number",
                RuleType = "Custom",
                Configuration = @"{
                    ""script"": ""if (!field) return null; var digits = field.replace(/\\D/g, ''); if (digits.length === 10) return '(' + digits.substr(0,3) + ') ' + digits.substr(3,3) + '-' + digits.substr(6,4); return field;"",
                    ""fieldName"": ""PhoneNumber""
                }",
                Priority = 80,
                IsActive = true
            },

            // Rule 4: Standardize country names
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Standardize Country",
                RuleType = "Lookup",
                Configuration = @"{
                    ""fieldName"": ""Country"",
                    ""lookupTable"": {
                        ""US"": ""United States"",
                        ""USA"": ""United States"",
                        ""United States of America"": ""United States"",
                        ""UK"": ""United Kingdom"",
                        ""GB"": ""United Kingdom"",
                        ""CA"": ""Canada"",
                        ""CAN"": ""Canada""
                    }
                }",
                Priority = 70,
                IsActive = true
            },

            // Rule 5: Calculate age from date of birth
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Calculate Age",
                RuleType = "Custom",
                Configuration = @"{
                    ""script"": ""if (!data.DateOfBirth) return null; var dob = new Date(data.DateOfBirth); var today = new Date(); var age = today.getFullYear() - dob.getFullYear(); var m = today.getMonth() - dob.getMonth(); if (m < 0 || (m === 0 && today.getDate() < dob.getDate())) { age--; } return age;"",
                    ""fieldName"": ""Age""
                }",
                Priority = 60,
                IsActive = true
            },

            // Rule 6: Mask sensitive data (partial email)
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Mask Email for Display",
                RuleType = "Custom",
                Configuration = @"{
                    ""script"": ""if (!field) return null; var parts = field.split('@'); if (parts.length !== 2) return field; var username = parts[0]; var domain = parts[1]; var masked = username.length > 2 ? username.substr(0, 2) + '***' : '***'; return masked + '@' + domain;"",
                    ""fieldName"": ""MaskedEmail""
                }",
                Priority = 50,
                IsActive = false // Disabled by default
            },

            // Rule 7: Department code to full name
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Expand Department Code",
                RuleType = "Lookup",
                Configuration = @"{
                    ""fieldName"": ""Department"",
                    ""lookupTable"": {
                        ""ENG"": ""Engineering"",
                        ""HR"": ""Human Resources"",
                        ""FIN"": ""Finance"",
                        ""MKT"": ""Marketing"",
                        ""SALES"": ""Sales"",
                        ""IT"": ""Information Technology"",
                        ""OPS"": ""Operations""
                    }
                }",
                Priority = 40,
                IsActive = true
            },

            // Rule 8: Clean and trim all text fields
            new TransformationRule
            {
                EntityType = "User",
                RuleName = "Trim Whitespace",
                RuleType = "Custom",
                Configuration = @"{
                    ""script"": ""return typeof field === 'string' ? field.trim() : field;"",
                    ""applyToAllFields"": true
                }",
                Priority = 200, // High priority - run first
                IsActive = true
            }
        };
    }

    /// <summary>
    /// Seed sample rules into database
    /// </summary>
    public static async Task SeedSampleRulesAsync(ApplicationDbContext context)
    {
        // Check if rules already exist
        var existingRules = context.Set<TransformationRule>()
            .Where(r => r.EntityType == "User")
            .ToList();

        if (existingRules.Any())
        {
            // Rules already seeded
            return;
        }

        var sampleRules = GetSampleRules();
        foreach (var rule in sampleRules)
        {
            rule.CreatedAt = DateTime.UtcNow;
            rule.UpdatedAt = DateTime.UtcNow;
        }

        context.Set<TransformationRule>().AddRange(sampleRules);
        await context.SaveChangesAsync();
    }
}
