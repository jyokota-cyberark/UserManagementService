using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using UserManagementService.Models;

namespace UserManagementService.Services;

/// <summary>
/// Information about a single field/property in an entity schema
/// </summary>
public class SchemaFieldInfo
{
    public string FieldName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string FieldType { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public bool IsNavigationProperty { get; set; }
    public int? MaxLength { get; set; }
}

/// <summary>
/// Interface for building entity schemas from model types
/// </summary>
public interface IEntitySchemaBuilder
{
    /// <summary>
    /// Gets the schema for a specific entity type name (e.g., "User", "Role")
    /// </summary>
    List<SchemaFieldInfo> GetSchemaForEntity(string entityType);

    /// <summary>
    /// Gets the available entity type options
    /// </summary>
    List<EntityTypeOption> GetAvailableEntityTypes();

    /// <summary>
    /// Gets the model type for a given entity name
    /// </summary>
    Type? GetModelTypeForEntity(string entityType);
}

/// <summary>
/// Option for entity type selection
/// </summary>
public class EntityTypeOption
{
    public string Value { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// Service that derives entity schemas from model types using reflection
/// </summary>
public class EntitySchemaBuilder : IEntitySchemaBuilder
{
    private readonly Dictionary<string, Type> _entityTypeMap = new()
    {
        { "User", typeof(User) },
        { "Role", typeof(Role) },
        { "RolePermission", typeof(RolePermission) },
        { "Permission", typeof(Permission) }
    };

    private static readonly HashSet<string> ExcludedProperties = new()
    {
        "UserRoles",
        "RolePermissions",
        "Roles",
        "Permissions",
        "Items",
        "Role",
        "Permission",
        "User"
    };

    public List<SchemaFieldInfo> GetSchemaForEntity(string entityType)
    {
        var modelType = GetModelTypeForEntity(entityType);
        if (modelType == null)
        {
            return new List<SchemaFieldInfo>();
        }

        return GetSchemaForType(modelType);
    }

    public List<SchemaFieldInfo> GetSchemaForType(Type modelType)
    {
        var schema = new List<SchemaFieldInfo>();

        var properties = modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var property in properties)
        {
            // Skip navigation properties (excluded list)
            if (ExcludedProperties.Contains(property.Name))
            {
                continue;
            }

            // Skip properties that are not scalar types (complex objects)
            if (!IsScalarType(property.PropertyType))
            {
                continue;
            }

            var fieldInfo = new SchemaFieldInfo
            {
                FieldName = property.Name,
                DisplayName = ConvertCamelCaseToDisplay(property.Name),
                FieldType = GetTypeName(property.PropertyType),
                IsRequired = IsPropertyRequired(property),
                IsNavigationProperty = false,
                Description = GetPropertyDescription(property),
                MaxLength = GetMaxLength(property)
            };

            schema.Add(fieldInfo);
        }

        return schema.OrderBy(f => f.FieldName).ToList();
    }

    public List<EntityTypeOption> GetAvailableEntityTypes()
    {
        return _entityTypeMap
            .Keys
            .OrderBy(k => k)
            .Select(k => new EntityTypeOption { Value = k, Label = k })
            .ToList();
    }

    public Type? GetModelTypeForEntity(string entityType)
    {
        return _entityTypeMap.TryGetValue(entityType, out var modelType) ? modelType : null;
    }

    private bool IsScalarType(Type type)
    {
        if (type == null)
        {
            return false;
        }

        var underlyingType = Nullable.GetUnderlyingType(type) ?? type;

        return underlyingType.IsPrimitive
            || underlyingType == typeof(string)
            || underlyingType == typeof(decimal)
            || underlyingType == typeof(DateTime)
            || underlyingType == typeof(DateTimeOffset)
            || underlyingType == typeof(TimeSpan)
            || underlyingType == typeof(Guid)
            || underlyingType.IsEnum;
    }

    private bool IsPropertyRequired(PropertyInfo property)
    {
        if (Nullable.GetUnderlyingType(property.PropertyType) != null)
        {
            return false;
        }

        var requiredAttribute = property.GetCustomAttribute<RequiredAttribute>();
        if (requiredAttribute != null)
        {
            return true;
        }

        return property.PropertyType.IsValueType && property.PropertyType != typeof(string);
    }

    private string GetPropertyDescription(PropertyInfo property)
    {
        var descAttr = property.GetCustomAttribute<DescriptionAttribute>();
        if (descAttr != null)
        {
            return descAttr.Description;
        }

        var displayAttr = property.GetCustomAttribute<DisplayAttribute>();
        if (displayAttr != null)
        {
            return displayAttr.Description ?? string.Empty;
        }

        return string.Empty;
    }

    private int? GetMaxLength(PropertyInfo property)
    {
        var maxLengthAttr = property.GetCustomAttribute<MaxLengthAttribute>();
        if (maxLengthAttr != null)
        {
            return maxLengthAttr.Length;
        }

        var stringLengthAttr = property.GetCustomAttribute<StringLengthAttribute>();
        if (stringLengthAttr != null)
        {
            return stringLengthAttr.MaximumLength;
        }

        return null;
    }

    private string GetTypeName(Type type)
    {
        var underlyingType = Nullable.GetUnderlyingType(type) ?? type;

        if (underlyingType == typeof(string))
        {
            return "string";
        }

        if (underlyingType == typeof(int) || underlyingType == typeof(long) || underlyingType == typeof(short))
        {
            return "integer";
        }

        if (underlyingType == typeof(decimal) || underlyingType == typeof(double) || underlyingType == typeof(float))
        {
            return "number";
        }

        if (underlyingType == typeof(bool))
        {
            return "boolean";
        }

        if (underlyingType == typeof(DateTime) || underlyingType == typeof(DateTimeOffset))
        {
            return "datetime";
        }

        if (underlyingType == typeof(TimeSpan))
        {
            return "time";
        }

        if (underlyingType == typeof(Guid))
        {
            return "guid";
        }

        return "string";
    }

    private string ConvertCamelCaseToDisplay(string camelCase)
    {
        var chars = new List<char>();
        foreach (var c in camelCase)
        {
            if (char.IsUpper(c) && chars.Count > 0)
            {
                chars.Add(' ');
            }

            chars.Add(c);
        }

        return new string(chars.ToArray());
    }
}
