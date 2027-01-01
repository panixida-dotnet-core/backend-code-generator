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

    internal string? FindTestDirectory(string root, string layer, string projectSuffix, bool required)
    {
        var moduleDirectory = Path.GetDirectoryName(Path.GetDirectoryName(Project.ProjectFile))!;
        var sourceRoot = Path.Combine(root, "src");
        var relative = Path.GetRelativePath(sourceRoot, moduleDirectory);
        if (relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            relative = Path.GetRelativePath(root, moduleDirectory);
        }

        var name = $"{Project.Module}.{projectSuffix}";
        var directory = Path.Combine(root, "tests", relative, name);
        if (!File.Exists(Path.Combine(directory, $"{name}.csproj")))
        {
            return required
                ? throw new InvalidOperationException($"Test project '{name}' was not found in '{directory}'.")
                : null;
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
