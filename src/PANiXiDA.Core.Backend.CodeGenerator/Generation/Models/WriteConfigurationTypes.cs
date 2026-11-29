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
            .Prepend(entity)
            .Prepend(aggregate);
        if (parentId is not null)
        {
            types = types.Append(parentId);
        }

        string[] efTypes = model.Child is null
            ? ["AuditableEntityConfiguration`1", "EntityTypeBuilder`1"]
            : ["IEntityTypeConfiguration`1", "EntityTypeBuilder`1", "DeleteBehavior", "PropertyAccessMode"];

        var reservedNames = model.Module.Split('.')
            .Concat(WriteAggregateNaming.PersistenceNamespaces)
            .Append(model.AggregateFeature)
            .Append($"{model.Resource}Configuration");
        if (model.Child is not null)
        {
            reservedNames = reservedNames.Append($"{model.Resource}RelationshipConfiguration");
        }

        var references = DomainTypeReferences.Create(types, aggregate, [], efTypes, reservedNames);
        return new WriteConfigurationTypes(
            references.Imports,
            references.Aliases,
            references.Names[aggregate],
            references.Names[entity],
            references.Names[id],
            parentId is null ? null : references.Names[parentId],
            references.GetTemplateNames());
    }
}
