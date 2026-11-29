using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record WriteConfigurationTypes(
    IReadOnlyList<string> Imports,
    IReadOnlyList<string> Aliases,
    string AggregateType,
    string EntityType,
    string IdType,
    string? ParentIdType,
    IReadOnlyDictionary<string, string> DomainTypes)
{
    internal static WriteConfigurationTypes Create(ResourceModel model, Type aggregate, Type entity, Type id, Type? parentId)
    {
        var types = DomainTypeReferences.GetFieldTypes(entity, model.Fields.Where(field => field.ValueObject is not null && !field.Composite))
            .Prepend(id)
            .Prepend(entity);
        if (parentId is not null)
        {
            types = types.Append(parentId);
        }

        string[] efTypes = model.Child is null
            ? ["AuditableEntityConfiguration`1", "EntityTypeBuilder`1", "DeleteBehavior", "PropertyAccessMode"]
            : ["IEntityTypeConfiguration`1", "EntityTypeBuilder`1"];

        var reservedNames = model.Module.Split('.')
            .Concat(WriteAggregateNaming.PersistenceNamespaces)
            .Append(model.AggregateFeature)
            .Append($"{model.Resource}Configuration");

        var references = DomainTypeReferences.Create(types, aggregate, [], efTypes, reservedNames);
        return new WriteConfigurationTypes(
            references.Imports,
            references.Aliases,
            references.Names.GetValueOrDefault(aggregate, $"global::{aggregate.FullName}"),
            references.Names[entity],
            references.Names[id],
            parentId is null ? null : references.Names[parentId],
            references.GetTemplateNames());
    }

    internal static string GetLambdaParameter(string name, string? enclosingParameter)
    {
        var parameter = char.ToLowerInvariant(name[0]) + name[1..];
        if (parameter == "builder")
        {
            parameter = "builderValue";
        }

        if (parameter == enclosingParameter?.TrimStart('@'))
        {
            parameter += "Value";
        }

        return CSharpIdentifier.Escape(parameter, isAsync: false);
    }
}
