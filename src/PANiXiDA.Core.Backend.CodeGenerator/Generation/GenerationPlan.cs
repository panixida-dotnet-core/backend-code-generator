using System.Reflection;
using System.Runtime.Loader;
using System.Text;

using Scriban;
using Scriban.Runtime;
using Scriban.Syntax;

using PANiXiDA.Core.Backend.CodeGenerator.Configuration;
using PANiXiDA.Core.Backend.CodeGenerator.FileSystem;
using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;
using PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;
using PANiXiDA.Core.Backend.CodeGenerator.Templating;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation;

internal sealed class GenerationPlan(RepositoryLayout repository) : IDisposable
{
    private const string ResourcePlaceholder = "__Resource__";
    private const string FeaturePlaceholder = "__Feature__";
    private const string ChildArtifactPrefix = "Child";
    private const string EndpointsArtifactName = "Endpoints";
    private const string ChildEndpointsArtifactName = ChildArtifactPrefix + EndpointsArtifactName;
    private const string ReadDbModelArtifactName = "ReadDbModel";
    private const string ChildReadDbModelName = ChildArtifactPrefix + ReadDbModelArtifactName;
    private const string ConfigurationArtifactName = "Configuration";
    private const string ChildConfigurationName = ChildArtifactPrefix + ConfigurationArtifactName;
    private const string ReadRepositoryArtifactName = "ReadRepository";
    private const string ReadRepositoryContractArtifactName = "IReadRepository";
    private const string ChildReadRepositoryArtifactName = ChildArtifactPrefix + ReadRepositoryArtifactName;
    private const string ChildReadRepositoryContractArtifactName = ChildArtifactPrefix + ReadRepositoryContractArtifactName;
    private const string DetailsReadModelArtifactName = "DetailsReadModel";
    private const string ChildDetailsReadModelArtifactName = ChildArtifactPrefix + DetailsReadModelArtifactName;
    private const string ListItemReadModelArtifactName = "ListItemReadModel";
    private const string ChildListItemReadModelArtifactName = ChildArtifactPrefix + ListItemReadModelArtifactName;
    private const string FilterArtifactName = "Filter";
    private const string ChildFilterArtifactName = ChildArtifactPrefix + FilterArtifactName;

    private static readonly HashSet<string> s_storageArtifacts =
    [
        ConfigurationArtifactName, ChildConfigurationName, ReadDbModelArtifactName, ChildReadDbModelName,
        "DetailsReadModelMapper", "ChildDetailsReadModelMapper", "ListItemReadModelMapper", "ChildListItemReadModelMapper"
    ];

    private readonly Dictionary<string, TemplateArtifact> _catalog = LoadCatalog(EmbeddedTemplates.Paths);
    private readonly Dictionary<string, Template> _parsedTemplates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Assembly Assembly, AssemblyLoadContext Context)> _domains =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _routes = new(StringComparer.Ordinal);
    private readonly List<PlannedArtifact> _outputs = [];
    private readonly Dictionary<ResourceTarget, List<(ResourceSettings Model, JobSettings Job)>> _aggregateJobs = [];

    public void Dispose()
    {
        foreach (var domain in _domains.Values)
        {
            domain.Context.Unload();
        }
    }

    internal async Task AddJobAsync(JobSettings job, CancellationToken cancellationToken)
    {
        ValidateJob(job);
        if (!job.DeleteGenerated)
        {
            job = UseAggregateReadRepositories(job);
        }

        var artifacts = job.GeneratedFiles.Select(name => _catalog[name]).ToArray();
        var rootArtifacts = artifacts.Where(artifact => !artifact.Child).ToArray();
        var childArtifacts = artifacts.Where(artifact => artifact.Child).ToArray();
        var project = DomainProject.Find(repository, job.PathToModels);
        var assembly = job.DeleteGenerated && childArtifacts.Length == 0
            ? null
            : await GetDomainAsync(project, cancellationToken);

        foreach (var settings in job.Models)
        {
            AddModel(job, project, assembly, settings, rootArtifacts, childArtifacts);
        }
    }

    private static JobSettings UseAggregateReadRepositories(JobSettings job)
    {
        if (!job.GeneratedFiles.Any(name => name is ChildReadRepositoryContractArtifactName or ChildReadRepositoryArtifactName))
        {
            return job;
        }

        return job with
        {
            GeneratedFiles = [.. job.GeneratedFiles.Select(AggregateReadArtifact).Distinct(StringComparer.Ordinal)],
            Templates = UseAggregateArtifactKeys(job.Templates),
            OutputDirectory = UseAggregateArtifactKeys(job.OutputDirectory)
        };
    }

    private static Dictionary<string, string>? UseAggregateArtifactKeys(IReadOnlyDictionary<string, string>? values)
    {
        if (values is null)
        {
            return null;
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in values)
        {
            var artifact = AggregateReadArtifact(name);
            if (!result.TryAdd(artifact, value) && result[artifact] != value)
            {
                throw new InvalidOperationException($"'{artifact}' has conflicting overrides for the aggregate and its children.");
            }
        }

        return result;
    }

    private static string AggregateReadArtifact(string name) =>
        name is ChildReadRepositoryContractArtifactName or ChildReadRepositoryArtifactName
            ? name[ChildArtifactPrefix.Length..]
            : name;

    internal List<OutputChange> BuildChanges(CancellationToken cancellationToken)
    {
        var changes = new List<OutputChange>(_outputs.Count);
        foreach (var output in _outputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var model = GetTemplateModel(output);
            var change = PlanChange(
                repository, model, output.Job, output.Artifact, output.Path, _parsedTemplates);
            if (change is not null)
            {
                changes.Add(change);
            }
        }

        return changes;
    }

    internal static Dictionary<string, TemplateArtifact> LoadCatalog(IEnumerable<string> paths)
    {
        var catalog = new Dictionary<string, TemplateArtifact>(StringComparer.Ordinal);
        foreach (var path in paths.Where(path => path.EndsWith(".cs.sbn", StringComparison.Ordinal)))
        {
            var separator = path.IndexOf('/');
            if (separator < 0
                || path[..separator] is not (ModuleLayer.Domain or ModuleLayer.Application
                    or ModuleLayer.Infrastructure or ModuleLayer.Presentation))
            {
                continue;
            }

            var outputFile = path[(separator + 1)..^".sbn".Length];
            var name = Path.GetFileNameWithoutExtension(outputFile)
                .Replace(ResourcePlaceholder, string.Empty, StringComparison.Ordinal)
                .Replace(FeaturePlaceholder, string.Empty, StringComparison.Ordinal);
            var artifact = new TemplateArtifact(name, path[..separator], outputFile, path, Child: false);
            if (!catalog.TryAdd(name, artifact))
            {
                throw new InvalidOperationException($"Duplicate artifact name '{name}' in the bundled templates.");
            }

            if (name is not ("IRepository" or "Repository"))
            {
                var child = artifact with { Name = ChildArtifactPrefix + name, Child = true };
                catalog.Add(child.Name, child);
            }
        }

        return catalog;
    }

    private async Task<Assembly> GetDomainAsync(DomainProject project, CancellationToken cancellationToken)
    {
        if (!_domains.TryGetValue(project.ProjectFile, out var domain))
        {
            domain = await project.BuildAsync(repository.Root, cancellationToken);
            _domains.Add(project.ProjectFile, domain);
        }

        return domain.Assembly;
    }

    private void AddModel(
        JobSettings job,
        DomainProject project,
        Assembly? assembly,
        ResourceSettings? settings,
        TemplateArtifact[] rootArtifacts,
        TemplateArtifact[] childArtifacts)
    {
        if (settings is null)
        {
            throw new InvalidOperationException("The models array cannot contain null entries.");
        }

        var target = project.Locate(settings.Aggregate);
        if (!job.DeleteGenerated)
        {
            if (!_aggregateJobs.TryGetValue(target, out var jobs))
            {
                jobs = [];
                _aggregateJobs.Add(target, jobs);
            }

            jobs.Add((settings, job));
        }

        if (rootArtifacts.Length > 0)
        {
            var model = job.DeleteGenerated
                ? null
                : ResourceModelFactory.Create(
                    assembly!,
                    target,
                    settings,
                    includeCreate: rootArtifacts.Any(artifact => artifact.Name.StartsWith("Create", StringComparison.Ordinal)),
                    includeUpdate: rootArtifacts.Any(artifact => artifact.Name.StartsWith("Update", StringComparison.Ordinal)));
            AddArtifacts(target, target.Aggregate, model, job, rootArtifacts);
        }

        if (childArtifacts.Length == 0)
        {
            return;
        }

        AddChildren(target, assembly!, settings, job, childArtifacts);
    }

    private void AddChildren(
        ResourceTarget target,
        Assembly assembly,
        ResourceSettings settings,
        JobSettings job,
        TemplateArtifact[] artifacts)
    {
        if (settings.Children is not { Count: > 0 })
        {
            throw new InvalidOperationException($"'{target.Aggregate}' requires children for Child artifacts.");
        }

        var childNames = artifacts.Select(artifact => artifact.Name).ToArray();
        var aggregate = DomainTypeInspector.GetAggregate(assembly, target);
        foreach (var child in settings.Children)
        {
            var (childTarget, entity) = target.ForChild(aggregate, child);
            var model = job.DeleteGenerated
                ? null
                : ResourceModelFactory.CreateChild(target, childTarget, (aggregate, entity), settings.Route, child, childNames);
            AddArtifacts(childTarget, $"{target.Aggregate}.{child.Collection}", model, job, artifacts, target);
        }
    }

    private void AddArtifacts(
        ResourceTarget target, string owner, ResourceModel? model, JobSettings job, TemplateArtifact[] artifacts,
        ResourceTarget? parent = null)
    {
        if (model is not null
            && artifacts.Any(artifact => artifact.Name is EndpointsArtifactName or ChildEndpointsArtifactName))
        {
            var route = model.Child is null
                ? model.Route
                : model.Route.Replace(model.Child.RouteId.ToLowerInvariant() + ":guid", "parentid:guid", StringComparison.Ordinal);
            RegisterRoute(_routes, route, owner);
        }

        foreach (var artifact in artifacts)
        {
            var path = GetOutputPath(repository, target, job, artifact, parent: parent)!;
            if (HasMatchingReadRepository(target, job, artifact, path))
            {
                continue;
            }

            if (!_paths.Add(path) || Directory.Exists(path))
            {
                throw new InvalidOperationException(
                    $"'{GetRelativePath(repository, path)}' is not a unique file path.");
            }

            _outputs.Add(new PlannedArtifact(target, model, job, artifact, path, parent));
        }
    }

    private bool HasMatchingReadRepository(ResourceTarget target, JobSettings job, TemplateArtifact artifact, string path)
    {
        if (artifact.Name is not (ReadRepositoryContractArtifactName or ReadRepositoryArtifactName)
            || job.DeleteGenerated
            || _outputs.Find(candidate => candidate.Target == target
                && candidate.Artifact == artifact && !candidate.Job.DeleteGenerated) is not { } existing)
        {
            return false;
        }

        if (existing.Path != path || existing.Job.OverwriteExisting != job.OverwriteExisting
            || existing.Job.Templates?.GetValueOrDefault(artifact.Name) != job.Templates?.GetValueOrDefault(artifact.Name))
        {
            throw new InvalidOperationException($"'{GetRelativePath(repository, path)}' has conflicting read repository jobs.");
        }

        return true;
    }

    private ResourceModel? GetTemplateModel(PlannedArtifact output)
    {
        if (output.Model is not { } model)
        {
            return null;
        }

        if (output.Artifact.Name == ConfigurationArtifactName)
        {
            return model with
            {
                ChildRelationships = [.. GetChildArtifacts(output, ChildConfigurationName)
                    .Select(child => child.Model!)
                    .DistinctBy(child => child.Child!.Collection)]
            };
        }

        var name = output.Artifact.Child ? output.Artifact.Name[ChildArtifactPrefix.Length..] : output.Artifact.Name;
        var isReadRepository = name is ReadRepositoryContractArtifactName or ReadRepositoryArtifactName;
        var hasListItemReadModel = isReadRepository && HasArtifact(output, ListItemReadModelArtifactName);
        var usesFilter = hasListItemReadModel
            || name is "GetListQuery" or "GetListQueryValidator" or "GetListHandler" or "GetListEndpoint" or "GetListMapper";

        return model with
        {
            HasDetailsReadModel = isReadRepository && HasArtifact(output, DetailsReadModelArtifactName),
            HasListItemReadModel = hasListItemReadModel,
            HasDetailsEndpoint = name == "CreateEndpoint" && HasArtifact(output, "GetDetailsEndpoint"),
            HasFilter = usesFilter && HasArtifact(output, FilterArtifactName),
            HasFilterValidator = name == "GetListQueryValidator" && HasArtifact(output, "FilterValidator"),
            ChildReadOperations = isReadRepository
                ? GetChildReadOperations(output)
                : [],
            ChildReadDbModels = output.Artifact.Name == ReadDbModelArtifactName
                ? [.. GetChildArtifacts(output, ChildReadDbModelName)
                    .Select(child => child.Model!)
                    .DistinctBy(child => child.Child!.Collection)]
                : []
        };
    }

    private ResourceModel[] GetChildReadOperations(PlannedArtifact output)
    {
        var details = GetChildArtifacts(output, ChildDetailsReadModelArtifactName).ToDictionary(child => child.Target);
        var list = GetChildArtifacts(output, ChildListItemReadModelArtifactName).ToDictionary(child => child.Target);
        var filters = GetChildArtifacts(output, ChildFilterArtifactName).ToDictionary(child => child.Target);
        return [.. details.Values.Concat(list.Values).DistinctBy(child => child.Target).Select(child => child.Model! with
        {
            HasDetailsReadModel = details.ContainsKey(child.Target),
            HasListItemReadModel = list.ContainsKey(child.Target),
            HasFilter = list.ContainsKey(child.Target) && filters.ContainsKey(child.Target),
            SearchFields = filters.TryGetValue(child.Target, out var filter) ? filter.Model!.SearchFields : []
        })];
    }

    private Dictionary<ResourceTarget, PlannedArtifact>.ValueCollection GetChildArtifacts(PlannedArtifact output, string artifactName)
    {
        var artifact = _catalog[artifactName];
        var children = _outputs
            .Where(candidate => candidate.Parent == output.Target && candidate.Artifact == artifact && candidate.Model is not null)
            .DistinctBy(candidate => candidate.Target)
            .ToDictionary(candidate => candidate.Target);
        var jobsWithChildren = _aggregateJobs[output.Target].Where(job => job.Model.Children is { Count: > 0 });
        foreach (var (settings, job) in jobsWithChildren)
        {
            var aggregate = DomainTypeInspector.GetAggregate(_domains[output.Target.Project.ProjectFile].Assembly, output.Target);
            foreach (var child in settings.Children!)
            {
                if (output.Target.FindChild(aggregate, child) is not { } resolved)
                {
                    continue;
                }

                var (target, entity) = resolved;
                if (children.ContainsKey(target) || !HasArtifact(target, job, artifactName, output.Target))
                {
                    continue;
                }

                var model = ResourceModelFactory.CreateChild(
                    output.Target, target, (aggregate, entity), settings.Route, child, []);
                children.Add(target, output with { Target = target, Model = model, Artifact = artifact, Parent = output.Target, Job = job });
            }
        }

        return children.Values;
    }

    private bool HasArtifact(PlannedArtifact output, string name)
    {
        var artifactName = output.Artifact.Child ? ChildArtifactPrefix + name : name;
        return HasArtifact(output.Target, output.Job, artifactName, output.Parent);
    }

    private bool HasArtifact(ResourceTarget target, JobSettings job, string artifactName, ResourceTarget? parent)
    {
        if (_outputs.Any(candidate => candidate.Target == target
            && candidate.Artifact.Name == artifactName && !candidate.Job.DeleteGenerated))
        {
            return true;
        }

        var path = GetOutputPath(repository, target, job, _catalog[artifactName], required: false, parent: parent);
        return path is not null && !_paths.Contains(path) && File.Exists(path);
    }

    private void ValidateJob(JobSettings? job)
    {
        if (job is null
            || job.Models is not { Count: > 0 }
            || job.GeneratedFiles is not { Count: > 0 })
        {
            throw new InvalidOperationException("Each job requires nonempty models and generatedFiles arrays.");
        }

        if (job.OverwriteExisting && job.DeleteGenerated)
        {
            throw new InvalidOperationException(
                "overwriteExisting and deleteGenerated cannot both be true in one job.");
        }

        if (HasEmptyPath(job.Templates) || HasEmptyPath(job.OutputDirectory))
        {
            throw new InvalidOperationException("Template and output directory overrides must be nonempty paths.");
        }

        var invalidArtifact = job.GeneratedFiles.Concat(job.OutputDirectory?.Keys ?? [])
            .Where(name => name is null || !_catalog.ContainsKey(name))
            .Select(name => name ?? string.Empty)
            .FirstOrDefault();
        if (invalidArtifact is not null)
        {
            throw new InvalidOperationException($"Unknown generated file '{invalidArtifact}'.");
        }

        var invalidTemplate = (job.Templates?.Keys ?? [])
            .FirstOrDefault(name => !_catalog.ContainsKey(name) && !PartialTemplateLoader.IsBundled(name));
        if (invalidTemplate is not null)
        {
            throw new InvalidOperationException($"Unknown template '{invalidTemplate}'.");
        }
    }

    private static bool HasEmptyPath(IReadOnlyDictionary<string, string>? overrides) =>
        overrides is not null && overrides.Values.Any(string.IsNullOrWhiteSpace);

    private static void RegisterRoute(Dictionary<string, string> routes, string route, string aggregate)
    {
        if (!routes.TryAdd(route, aggregate) && routes[route] != aggregate)
        {
            throw new InvalidOperationException($"The route '{route}' is configured for more than one aggregate.");
        }
    }

    private static string? GetOutputPath(
        RepositoryLayout repository,
        ResourceTarget target,
        JobSettings job,
        TemplateArtifact artifact,
        bool required = true,
        ResourceTarget? parent = null)
    {
        var belongsToParent = (artifact.Layer is ModuleLayer.Application or ModuleLayer.Infrastructure
            && artifact.RelativePath.StartsWith("Read/", StringComparison.Ordinal))
            || artifact.Name is ChildConfigurationName or ChildReadRepositoryContractArtifactName;
        var directoryTarget = (belongsToParent ? parent : null) ?? target;
        var file = artifact.RelativePath.Replace(ResourcePlaceholder, target.Resource, StringComparison.Ordinal)
            .Replace(FeaturePlaceholder, target.Feature, StringComparison.Ordinal);

        if (job.OutputDirectory?.TryGetValue(artifact.Name, out var configuredDirectory) == true)
        {
            var expanded = target.ExpandOutputDirectory(configuredDirectory);
            var destination = repository.ResolvePath(expanded, repository.Root);
            return repository.ResolvePath(Path.Combine(destination, Path.GetFileName(file)), repository.Root);
        }

        var directory = required
            ? directoryTarget.DefaultDirectory(artifact.Layer)
            : directoryTarget.FindDefaultDirectory(artifact.Layer);
        return directory is null ? null : repository.ResolvePath(Path.Combine(directory, file), repository.Root);
    }

    private static OutputChange? PlanChange(
        RepositoryLayout repository,
        ResourceModel? model,
        JobSettings job,
        TemplateArtifact artifact,
        string path,
        Dictionary<string, Template> parsedTemplates)
    {
        var previous = File.Exists(path) ? File.ReadAllBytes(path) : null;
        var label = GetRelativePath(repository, path);
        if (job.DeleteGenerated)
        {
            return previous is null ? null : new OutputChange(path, previous, null);
        }

        if (previous is not null && !job.OverwriteExisting)
        {
            throw new InvalidOperationException(
                $"Cannot replace '{label}': it already exists and overwriteExisting is false.");
        }

        var templatePath = job.Templates?.TryGetValue(artifact.Name, out var overridePath) == true
            ? repository.ResolvePath(overridePath, repository.TemplateBaseDirectory)
            : artifact.SourcePath;
        if (templatePath == artifact.SourcePath)
        {
            ValidateBuiltInArtifact(artifact.Name, model!);
        }

        var partials = new PartialTemplateLoader(repository, job.Templates);
        var source = Render(templatePath, model, parsedTemplates, partials);
        return new OutputChange(path, previous, Encoding.UTF8.GetBytes(source));
    }

    private static void ValidateBuiltInArtifact(string name, ResourceModel model)
    {
        if (name == ReadRepositoryArtifactName)
        {
            foreach (var child in model.ChildReadOperations)
            {
                ValidateChildForeignKey(child);
            }
        }

        if (!s_storageArtifacts.Contains(name))
        {
            return;
        }

        if (name is ChildConfigurationName or ChildReadDbModelName)
        {
            ValidateChildForeignKey(model);
        }

        foreach (var relationship in model.ChildRelationships)
        {
            ValidateChildForeignKey(relationship);
        }

        StorageComponent.Validate(model.Fields, model.Child?.ForeignKey);
    }

    private static void ValidateChildForeignKey(ResourceModel model)
    {
        var child = model.Child!;
        if (child.ForeignKey is null)
        {
            throw new InvalidOperationException(
                $"'{model.Domain}.{child.Entity}' requires a public non-nullable foreign-key property of type '{child.ParentId}'. "
                + $"If several properties match, name the parent key property '{child.ParentId}'.");
        }
    }

    private static string Render(
        string path,
        ResourceModel? model,
        Dictionary<string, Template> templates,
        PartialTemplateLoader partials)
    {
        if (!templates.TryGetValue(path, out var template))
        {
            var contents = Path.IsPathFullyQualified(path) ? File.ReadAllText(path) : EmbeddedTemplates.Read(path);
            template = Template.Parse(contents, path);
            if (template.HasErrors)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, template.Messages));
            }

            templates.Add(path, template);
        }

        var context = new TemplateContext
        {
            StrictVariables = true,
            EnableRelaxedMemberAccess = false,
            TemplateLoader = partials
        };
        var globals = new ScriptObject { ["model"] = model };
        globals.Import("csharp_argument", (Func<string, bool, string>)CSharpIdentifier.Escape);
        globals.Import("configuration_parameter", (Func<string, string?, string>)WriteConfigurationTypes.GetLambdaParameter);
        context.PushGlobal(globals);
        try
        {
            return template.Render(context).ReplaceLineEndings("\n").TrimEnd() + "\n";
        }
        catch (ScriptRuntimeException exception)
        {
            throw new InvalidOperationException($"Could not render template '{path}': {exception.Message}", exception);
        }
    }

    private static string GetRelativePath(RepositoryLayout repository, string path) =>
        Path.GetRelativePath(repository.Root, path);

    private sealed record PlannedArtifact(
        ResourceTarget Target, ResourceModel? Model, JobSettings Job, TemplateArtifact Artifact,
        string Path, ResourceTarget? Parent);
}
