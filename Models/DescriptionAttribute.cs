using System;

namespace UserManagementService.Models;

/// <summary>
/// Custom attribute to provide descriptions for entity properties
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class DescriptionAttribute : Attribute
{
    public string Description { get; }

    public DescriptionAttribute(string description)
    {
        Description = description;
    }
}
