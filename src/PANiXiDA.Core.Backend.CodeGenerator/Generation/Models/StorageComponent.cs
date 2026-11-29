using System.Text.RegularExpressions;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record StorageComponent(ValueComponent Component, string FieldName, bool OptionalOwner)
{
    private static readonly Regex s_snakeCaseBoundaries = new(
        @"(?<=\p{Ll})(?=[\p{Lu}\p{Lt}])|(?<=[\p{Lu}\p{Lt}])(?=[\p{Lu}\p{Lt}]\p{Ll})",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    public string Name => Component.Name;
    public string PropertyName
    {
        get
        {
            var joined = FieldName + Name;
            return GetColumnName(joined) == ColumnName ? joined : SeparatedName;
        }
    }

    public string ColumnName => GetColumnName(SeparatedName);
    public bool Optional => Component.Type.EndsWith('?');
    public string ClrType => Component.Type == "string?" ? "string" : Component.Type;
    public string ReadType => OptionalOwner && !Optional ? Component.Type + "?" : Component.Type;
    public bool RequiredString => ReadType == "string";
    public string ReadValue
    {
        get
        {
            if (!OptionalOwner || Optional)
            {
                return PropertyName;
            }

            return ClrType == "string" ? PropertyName + "!" : PropertyName + "!.Value";
        }
    }

    private string SeparatedName => $"{FieldName}_{Name}";

    internal static void Validate(IReadOnlyList<CodeField> fields, string? foreignKey)
    {
        var properties = fields.Where(field => !field.Composite).Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        if (foreignKey is not null)
        {
            properties.Add(foreignKey);
        }

        var columns = properties.Select(GetColumnName).ToHashSet(StringComparer.Ordinal);
        foreach (var field in fields.Where(field => field.Composite))
        {
            var components = field.StorageComponents;
            if (field.Optional && components.All(component => component.Optional))
            {
                throw new InvalidOperationException(
                    $"Optional complex property '{field.Name}' requires at least one non-nullable component for EF Core.");
            }

            foreach (var component in components)
            {
                var propertyAdded = properties.Add(component.PropertyName);
                var columnAdded = columns.Add(component.ColumnName);
                if (!propertyAdded || !columnAdded)
                {
                    throw new InvalidOperationException(
                        $"Complex property '{field.Name}.{component.Name}' conflicts with an existing mapping for column '{component.ColumnName}'.");
                }
            }
        }
    }

    private static string GetColumnName(string name) => s_snakeCaseBoundaries.Replace(name, "_").ToLowerInvariant();
}
