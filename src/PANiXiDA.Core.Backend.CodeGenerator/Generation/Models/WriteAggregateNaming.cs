using System.Collections.Frozen;

using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal static class WriteAggregateNaming
{
    private static readonly HashSet<string> s_persistenceNamespaces =
    [
        ModuleLayer.Domain, ModuleLayer.Application, ModuleLayer.Infrastructure,
        ModuleFolder.Persistence, "Core", "DependencyInjection", ModuleFolder.Features,
        ModuleFolder.Read, ModuleFolder.Write
    ];

    private static readonly HashSet<string?> s_sdkUsingNamespaces =
    [
        "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http",
        "System.Threading", "System.Threading.Tasks"
    ];

    private static readonly FrozenSet<string> s_sdkTypeNames = new[]
        {
            typeof(object), typeof(Console), typeof(Uri), typeof(FileSystemWatcher), typeof(Enumerable),
            typeof(Queryable), typeof(HttpClient), typeof(Barrier), typeof(Parallel)
        }
        .Select(type => type.Assembly)
        .Distinct()
        .SelectMany(assembly => assembly.ExportedTypes)
        .Where(type => !type.IsNested && s_sdkUsingNamespaces.Contains(type.Namespace))
        .Select(type => type.Name)
        .ToFrozenSet(StringComparer.Ordinal);

    internal static IReadOnlySet<string> PersistenceNamespaces => s_persistenceNamespaces;

    internal static bool RequiresAggregateAlias(string module, string feature, string aggregate)
    {
        return aggregate == feature
            || module.Split('.').Contains(aggregate, StringComparer.Ordinal)
            || s_persistenceNamespaces.Contains(aggregate)
            || ConflictsWithSdkType(aggregate);
    }

    internal static bool ConflictsWithSdkType(string name) => s_sdkTypeNames.Contains(name);
}
