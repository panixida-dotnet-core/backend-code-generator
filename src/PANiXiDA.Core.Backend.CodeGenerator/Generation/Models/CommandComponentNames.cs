namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal static class CommandComponentNames
{
    internal static CodeField[] Bind(IReadOnlyList<CodeField> fields, IReadOnlyList<string> identifierNames)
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

        return
        [
            .. fields.Select(field => field.Composite
                ? field with { CommandComponents = BindComponents(field, shortNames, usedNames) }
                : field)
        ];
    }

    private static CommandComponent[] BindComponents(
        CodeField field, HashSet<string> shortNames, HashSet<string> usedNames)
    {
        var components = field.Optional ? field.NullableFactoryComponents! : field.Components!;
        return
        [
            .. components.Select(component => new CommandComponent(
                shortNames.Contains(component.Name) ? component.Name : ReserveName(field.Name + component.Name, usedNames),
                field.Optional ? component.Type.TrimEnd('?') + "?" : component.Type,
                component.ParameterName))
        ];
    }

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
