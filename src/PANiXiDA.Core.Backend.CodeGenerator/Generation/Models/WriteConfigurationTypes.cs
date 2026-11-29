namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record WriteConfigurationTypes(
    IReadOnlyList<string> Imports,
    IReadOnlyList<string> Aliases,
    string AggregateType,
    string EntityType,
    string IdType,
    IReadOnlyDictionary<string, string> DomainTypes)
{
    internal static WriteConfigurationTypes Create(ResourceModel model, Type aggregate, Type entity, Type id)
    {
        var types = DomainTypeReferences.GetFieldTypes(entity, model.Fields.Where(field => field.ValueObject is not null))
            .Prepend(id)
            .Prepend(entity)
            .Prepend(aggregate);
        string[] efTypes = model.Child is null
            ? ["AuditableEntityConfiguration`1", "EntityTypeBuilder`1"]
            : ["IEntityTypeConfiguration`1", "EntityTypeBuilder`1", "OwnedNavigationBuilder`2"];
        if (model.HasCompoundFields)
        {
            efTypes = [.. efTypes, "JsonSerializer", "InvalidOperationException"];
        }

        var reservedNames = model.Module.Split('.')
            .Concat(WriteAggregateNaming.PersistenceNamespaces)
            .Append(model.AggregateFeature)
            .Append($"{model.Resource}Configuration")
            .Concat(model.Fields.Where(field => field.Composite).Select(field => $"{field.Name}Storage"));
        var references = DomainTypeReferences.Create(types, aggregate, [], efTypes, reservedNames);
        return new WriteConfigurationTypes(
            references.Imports,
            references.Aliases,
            references.Names[aggregate],
            references.Names[entity],
            references.Names[id],
            references.GetTemplateNames());
    }
}
