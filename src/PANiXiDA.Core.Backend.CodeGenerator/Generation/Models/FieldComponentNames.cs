namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal static class FieldComponentNames
{
    internal static CodeField[] BindCommands(IReadOnlyList<CodeField> fields, IReadOnlyList<string> identifierNames)
    {
        var (shortNames, usedNames) = GetNames(fields, identifierNames);
        return
        [
            .. fields.Select(field => field.Composite
                ? field with { CommandComponents = BindCommandComponents(field, shortNames, usedNames) }
                : field)
        ];
    }

    internal static CodeField[] BindRead(IReadOnlyList<CodeField> fields)
    {
        var (shortNames, usedNames) = GetNames(fields, []);
        return
        [
            .. fields.Select(field => field.Composite
                ? field with
                {
                    ReadComponents =
                    [
                        .. field.StorageComponents.Select(component => new ReadComponent(
                            GetName(field.Name, component.Name, shortNames, usedNames), component))
                    ]
                }
                : field)
        ];
    }

    private static (HashSet<string> ShortNames, HashSet<string> UsedNames) GetNames(
        IReadOnlyList<CodeField> fields, IReadOnlyList<string> identifierNames)
    {
        var usedNames = fields.Where(field => !field.Composite)
            .Select(field => field.Name)
            .Concat(identifierNames)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shortNames = fields.Where(field => field.Composite)
            .SelectMany(field => field.Components!)
            .CountBy(component => component.Name, StringComparer.OrdinalIgnoreCase)
            .Where(name => name.Value == 1 && !usedNames.Contains(name.Key))
            .Select(name => name.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        usedNames.UnionWith(shortNames);

        return (shortNames, usedNames);
    }

    private static CommandComponent[] BindCommandComponents(
        CodeField field, HashSet<string> shortNames, HashSet<string> usedNames)
    {
        var components = field.Optional ? field.NullableFactoryComponents! : field.Components!;
        return
        [
            .. components.Select(component => new CommandComponent(
                GetName(field.Name, component.Name, shortNames, usedNames),
                field.Optional ? component.Type.TrimEnd('?') + "?" : component.Type,
                component.ParameterName))
        ];
    }

    private static string GetName(
        string fieldName, string componentName, HashSet<string> shortNames, HashSet<string> usedNames) =>
        shortNames.Contains(componentName) ? componentName : ReserveName(fieldName + componentName, usedNames);

    private static string ReserveName(string preferredName, HashSet<string> usedNames)
    {
        var name = preferredName;
        var suffix = 2;
        while (!usedNames.Add(name))
        {
            name = $"{preferredName}{suffix}";
            suffix++;
        }

        return name;
    }
}
