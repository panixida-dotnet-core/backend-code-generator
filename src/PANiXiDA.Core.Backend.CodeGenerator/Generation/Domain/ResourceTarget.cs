using System.Diagnostics.CodeAnalysis;

using PANiXiDA.Core.Backend.CodeGenerator.Configuration;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

internal sealed record ResourceTarget(DomainProject Project, string Feature, string Resource)
{
    public string Domain => $"{Project.Module}.{ModuleLayer.Domain}.{Feature}";

    public string Aggregate => $"{Domain}.{Resource}";

    internal (ResourceTarget Target, Type Entity) ForChild(Type aggregate, [NotNull] ChildSettings? child) =>
        FindChild(aggregate, child)
        ?? throw new InvalidOperationException($"'{Aggregate}.{child.Collection}' must be a public collection of child entities.");

    internal (ResourceTarget Target, Type Entity)? FindChild(Type aggregate, [NotNull] ChildSettings? child)
    {
        if (child is null || !DomainProject.IsIdentifier(child.Collection))
        {
            throw new InvalidOperationException(
                $"'{Aggregate}' requires a valid collection for each child.");
        }

        var entity = DomainTypeInspector.FindChildEntity(aggregate, child.Collection);
        return entity is null
            ? null
            : (new ResourceTarget(Project, Resource + child.Collection, entity.Name), entity);
    }

    internal string DefaultDirectory(string layer) => GetDefaultDirectory(layer, required: true)!;

    internal string? FindDefaultDirectory(string layer) => GetDefaultDirectory(layer, required: false);

    internal string TestDirectory(string root, string layer, string projectSuffix)
    {
        var moduleDirectory = Path.GetDirectoryName(Path.GetDirectoryName(Project.ProjectFile))!;
        var relative = Path.GetRelativePath(root, moduleDirectory).Split(Path.DirectorySeparatorChar);
        var modulePath = Path.Combine(relative[0] == "src" ? relative[1..] : relative);
        var name = $"{Project.Module}.{projectSuffix}";
        var directory = Path.Combine(root, "tests", modulePath, name);
        if (!File.Exists(Path.Combine(directory, $"{name}.csproj")))
        {
            throw new InvalidOperationException($"Test project '{name}' was not found in '{directory}'.");
        }

        return FeatureDirectory(Path.Combine(directory, layer), layer);
    }

    internal string ExpandOutputDirectory(string directory) =>
        directory.Replace("{Module}", Project.Module, StringComparison.Ordinal)
            .Replace("{ModuleName}", Project.ModuleName, StringComparison.Ordinal)
            .Replace("{Feature}", Feature, StringComparison.Ordinal)
            .Replace("{Resource}", Resource, StringComparison.Ordinal);

    private string? GetDefaultDirectory(string layer, bool required)
    {
        var domainDirectory = Path.GetDirectoryName(Project.ProjectFile)!;
        if (layer == ModuleLayer.Domain)
        {
            return Path.Combine(domainDirectory, Feature);
        }

        var moduleDirectory = Path.GetDirectoryName(domainDirectory);
        if (moduleDirectory is null)
        {
            return required
                ? throw new InvalidOperationException($"'{Project.ProjectFile}' has no module directory.")
                : null;
        }

        var projectName = $"{Project.Module}.{layer}";
        var projectDirectory = Path.Combine(moduleDirectory, projectName);

        if (!File.Exists(Path.Combine(projectDirectory, $"{projectName}.csproj")))
        {
            return required
                ? throw new InvalidOperationException($"Project '{projectName}' was not found in '{moduleDirectory}'.")
                : null;
        }

        return FeatureDirectory(projectDirectory, layer);
    }

    private string FeatureDirectory(string projectDirectory, string layer) => layer switch
    {
        ModuleLayer.Application => Path.Combine(projectDirectory, Feature),
        ModuleLayer.Infrastructure => Path.Combine(projectDirectory, ModuleFolder.Persistence, ModuleFolder.Features, Feature),
        ModuleLayer.Presentation => Path.Combine(projectDirectory, ModuleFolder.Features, Feature),
        _ => throw new InvalidOperationException($"Unknown template layer '{layer}'.")
    };
}
