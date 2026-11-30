using System.Reflection;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record DomainTypeReferences(
    IReadOnlyList<string> Imports,
    IReadOnlyList<string> Aliases,
    IReadOnlyDictionary<Type, string> Names)
{
    internal static DomainTypeReferences Create(
        IEnumerable<Type> referencedTypes,
        Type aggregate,
        IReadOnlyList<string> requiredImports,
        IReadOnlyList<string> externalTypes,
        IEnumerable<string> reservedNames)
    {
        var types = referencedTypes.Distinct().ToArray();
        var assemblies = types.Select(type => type.Assembly).Distinct().ToArray();
        var reserved = reservedNames
            .Concat(externalTypes.Select(name => name.Split('`')[0]))
            .ToHashSet(StringComparer.Ordinal);
        var namespaces = types.Select(type => type.Namespace).Distinct(StringComparer.Ordinal)
            .Where(@namespace => !externalTypes.Any(name => ExposesType(assemblies, @namespace, name)))
            .Concat(requiredImports)
            .ToHashSet(StringComparer.Ordinal);
        var imports = new SortedSet<string>(requiredImports, StringComparer.Ordinal);
        var aliases = new List<string>();
        var names = new Dictionary<Type, string>();
        var usedNames = types.Select(type => type.Name).Concat(reserved).ToHashSet(StringComparer.Ordinal);
        foreach (var type in types)
        {
            var shortName = type.Name;
            if (reserved.Contains(shortName) || WriteAggregateNaming.ConflictsWithSdkType(shortName)
                || !namespaces.Contains(type.Namespace)
                || namespaces.Any(@namespace => @namespace != type.Namespace && ExposesType(assemblies, @namespace, shortName)))
            {
                var prefix = type == aggregate ? "DomainAggregate" : $"Domain{shortName}";
                var alias = ReserveAlias(prefix, usedNames);
                names.Add(type, alias);
                aliases.Add($"{alias} = {type.FullName}");
                continue;
            }

            names.Add(type, shortName);
            if (type.Namespace is { } @namespace)
            {
                imports.Add(@namespace);
            }
        }

        return new DomainTypeReferences([.. imports], [.. aliases.Order(StringComparer.Ordinal)], names);
    }

    internal static IEnumerable<Type> GetFieldTypes(Type resource, IEnumerable<CodeField> fields) =>
        fields.Select(field => resource.GetProperty(field.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)!.PropertyType)
            .Select(type => Nullable.GetUnderlyingType(type) ?? type);

    internal IReadOnlyDictionary<string, string> GetTemplateNames() =>
        Names.ToDictionary(pair => $"global::{pair.Key.FullName}", pair => pair.Value, StringComparer.Ordinal);

    private static bool ExposesType(IEnumerable<Assembly> assemblies, string? @namespace, string name)
    {
        var qualifiedName = @namespace is null ? name : $"{@namespace}.{name}";
        return assemblies.Any(assembly => assembly.GetType(qualifiedName) is { IsPublic: true });
    }

    private static string ReserveAlias(string prefix, HashSet<string> usedNames)
    {
        var alias = prefix;
        var suffix = 2;
        while (!usedNames.Add(alias))
        {
            alias = $"{prefix}{suffix}";
            suffix++;
        }

        return alias;
    }
}
