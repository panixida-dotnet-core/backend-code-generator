using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record WriteHandlerTypes(
    IReadOnlyList<string> Imports,
    IReadOnlyList<string> Aliases,
    string AggregateType,
    string IdType,
    string? ParentIdType,
    IReadOnlyDictionary<string, string> DomainTypes)
{
    private static readonly string[] s_handlerTypes =
    [
        "CancellationToken", "Error", "Guid", "ICommandHandler`2", "IRequireTransaction", "Result", "Result`1", "Task", "Task`1"
    ];

    internal static WriteHandlerTypes Create(ResourceModel model, Type resource, Type id, Type? parentId, bool isUpdate)
    {
        var operation = isUpdate ? "Update" : "Create";
        var fields = isUpdate ? model.UpdateFields : model.CreateFields;
        var domainTypes = DomainTypeReferences.GetFieldTypes(resource, fields.Where(field => field.BindsDomainValue))
            .Prepend(parentId ?? resource);
        if (isUpdate)
        {
            domainTypes = domainTypes.Append(id);
        }

        var repositoryNamespace = model.AggregateDomain + ".Abstractions";
        var handlerTypes = s_handlerTypes.Append($"I{model.AggregateFeature}Repository").ToArray();
        var reservedNames = model.Module.Split('.')
            .Concat(
            [
                ModuleLayer.Domain, ModuleLayer.Application, ModuleLayer.Infrastructure, ModuleLayer.Presentation,
                model.Feature, model.AggregateFeature,
                ModuleFolder.Read, ModuleFolder.Write, "Create", "Update", "Delete"
            ])
            .Append($"{operation}{model.Resource}Handler")
            .Append($"{operation}{model.Resource}Command");
        var references = DomainTypeReferences.Create(domainTypes, resource, [repositoryNamespace], handlerTypes, reservedNames);
        return new WriteHandlerTypes(
            references.Imports,
            references.Aliases,
            references.Names.GetValueOrDefault(resource, resource.Name),
            references.Names.GetValueOrDefault(id, id.Name),
            parentId is null ? null : references.Names[parentId],
            references.GetTemplateNames());
    }
}
