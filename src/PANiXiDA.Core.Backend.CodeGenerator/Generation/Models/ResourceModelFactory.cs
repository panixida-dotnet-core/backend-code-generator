using System.Reflection;
using System.Text.RegularExpressions;

using Humanizer;

using PANiXiDA.Core.Backend.CodeGenerator.Configuration;
using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal static class ResourceModelFactory
{
    internal static ResourceModel Create(
        Assembly domainAssembly,
        ResourceTarget target,
        ResourceSettings settings,
        bool includeCreate = true,
        bool includeUpdate = true)
    {
        if (!IsRoute(settings.Route))
        {
            throw new InvalidOperationException(
                $"'{target.Aggregate}' requires a lowercase, single-segment route.");
        }

        var aggregate = DomainTypeInspector.GetAggregate(domainAssembly, target);
        var id = DomainTypeInspector.GetId(aggregate, DomainTypeInspector.AggregateRootType);
        var nullability = new NullabilityInfoContext();
        var fields = CodeFieldFactory.GetFields(aggregate, nullability);
        var create = includeCreate
            ? DomainTypeInspector.GetOperation(
                aggregate, DomainTypeInspector.CreateMethodName, isStatic: true, payload: aggregate)
            : null;
        var update = includeUpdate
            ? DomainTypeInspector.GetOperation(aggregate, "Update", isStatic: false, payload: null)
            : null;

        return MakeModel(
            target,
            (aggregate, id, null, null),
            settings.Route,
            (fields,
                create is null ? [] : CodeFieldFactory.BindParameters(create, fields, nullability),
                update is null ? [] : CodeFieldFactory.BindParameters(update, fields, nullability)),
            (settings.DetailsFields, settings.ListFields));
    }

    internal static ResourceModel CreateChild(
        Assembly domainAssembly,
        ResourceTarget parent,
        ResourceTarget target,
        string parentRoute,
        ChildSettings settings,
        IReadOnlyList<string> artifacts)
    {
        if (!IsRoute(parentRoute) || !IsRoute(settings.Route))
        {
            throw new InvalidOperationException(
                $"'{parent.Aggregate}' and its child require lowercase route segments.");
        }

        var aggregate = DomainTypeInspector.GetAggregate(domainAssembly, parent);
        var parentId = DomainTypeInspector.GetId(aggregate, DomainTypeInspector.AggregateRootType);
        var collection = aggregate.GetProperty(settings.Collection, BindingFlags.Instance | BindingFlags.Public);
        var entities = collection is { GetMethod.IsPublic: true }
            ? DomainTypeInspector.GetEntityElements(collection.PropertyType)
            : [];
        if (entities is not [{ IsPublic: true, IsClass: true, IsAbstract: false, IsGenericType: false } entity])
        {
            throw new InvalidOperationException(
                $"'{parent.Aggregate}.{settings.Collection}' must be a public collection of child entities.");
        }

        var id = DomainTypeInspector.GetId(entity, DomainTypeInspector.EntityType);
        var nullability = new NullabilityInfoContext();
        var foreignKey = DomainTypeInspector.FindParentForeignKey(entity, parentId, nullability);
        var fields = CodeFieldFactory.GetFields(entity, nullability, excludeProperty: foreignKey);
        if (fields.Any(field => field.Name == "ParentId"))
        {
            throw new InvalidOperationException(
                $"'{entity.FullName}.ParentId' is reserved for the generated association.");
        }

        var create = GetChildOperation(aggregate, settings.CreateMethod, id, artifacts, "ChildCreate");
        var update = GetChildOperation(aggregate, settings.UpdateMethod, null, artifacts, "ChildUpdate");
        var delete = GetChildOperation(aggregate, settings.DeleteMethod, null, artifacts, "ChildDelete");
        var createFields = create is null ? [] : CodeFieldFactory.BindParameters(create, fields, nullability);
        var updateFields = update is null ? [] : CodeFieldFactory.BindParameters(update, fields, nullability, id);
        if (delete is not null)
        {
            CodeFieldFactory.BindParameters(delete, [], nullability, id);
        }

        var routeId = char.ToLowerInvariant(parent.Resource[0]) + parent.Resource[1..] + "Id";
        var table = GetTableName(entity.Name);
        var child = new ChildModel(
            parent.Domain,
            parent.Feature,
            parent.Resource,
            parentId.Name,
            foreignKey,
            routeId,
            settings.Collection,
            entity.Name,
            table,
            GetReadNavigation(parent.Resource, target.Resource, foreignKey, fields),
            table != GetTableName(target.Resource),
            [.. CodeFieldFactory.GetFields(aggregate, nullability)
                .Where(field => field.RequiredString || (field.Composite && !field.Optional))],
            settings.CreateMethod,
            settings.UpdateMethod,
            update?.GetParameters()[0].Name,
            settings.DeleteMethod);
        return MakeModel(
            target,
            (entity, id, aggregate, parentId),
            $"{parentRoute}/{{{routeId.ToLowerInvariant()}:guid}}/{settings.Route}",
            (fields, createFields, updateFields),
            (settings.DetailsFields, settings.ListFields),
            child);
    }

    private static string GetTableName(string resource) =>
        resource.Pluralize(inputIsKnownToBeSingular: false).Underscore().ToLowerInvariant();

    private static string GetReadNavigation(
        string parentResource, string resource, string? foreignKey, IReadOnlyList<CodeField> fields)
    {
        var takenNames = fields.SelectMany(field => field.Composite
                ? field.StorageComponents.Select(component => component.PropertyName)
                : [field.Name])
            .Append(DomainTypeInspector.IdPropertyName)
            .Append(resource + "ReadDbModel")
            .ToHashSet(StringComparer.Ordinal);
        if (foreignKey is not null)
        {
            takenNames.Add(foreignKey);
        }

        var navigation = parentResource;
        var suffix = 1;
        while (takenNames.Contains(navigation))
        {
            navigation = $"Parent{parentResource}{suffix}";
            suffix++;
        }

        return navigation;
    }

    private static ResourceModel MakeModel(
        ResourceTarget target,
        (Type Resource, Type Id, Type? Parent, Type? ParentId) types,
        string route,
        (CodeField[] All, CodeField[] Create, CodeField[] Update) fields,
        (IReadOnlyList<string> Details, IReadOnlyList<string> List) projections,
        ChildModel? child = null)
    {
        var (resource, id, parent, parentId) = types;
        var readableFields = fields.All
            .Prepend(new CodeField(DomainTypeInspector.IdPropertyName, nameof(Guid), false, null, null, false))
            .ToArray();

        var model = new ResourceModel(
            target.Project.Module,
            target.Project.ModuleName,
            target.Feature,
            target.Resource,
            id.Namespace!,
            id.Name,
            route,
            fields.All,
            CommandComponentNames.Bind(fields.Create, child is null ? [] : ["ParentId"]),
            CommandComponentNames.Bind(fields.Update, child is null ? ["Id"] : ["Id", "ParentId"]),
            CodeFieldFactory.SelectProjection(projections.Details, readableFields, "detailsFields"),
            CodeFieldFactory.SelectProjection(projections.List, readableFields, "listFields"),
            child);

        return model with
        {
            ConfigurationTypes = WriteConfigurationTypes.Create(model, parent ?? resource, resource, id, parentId),
            CreateHandlerTypes = WriteHandlerTypes.Create(model, resource, id, parentId, isUpdate: false),
            UpdateHandlerTypes = WriteHandlerTypes.Create(model, resource, id, parentId, isUpdate: true)
        };
    }

    private static MethodInfo? GetChildOperation(
        Type aggregate, string? name, Type? payload, IReadOnlyList<string> artifacts, string operation)
    {
        if (!artifacts.Any(artifact => artifact.StartsWith(operation, StringComparison.Ordinal)))
        {
            return null;
        }

        if (!DomainProject.IsIdentifier(name))
        {
            throw new InvalidOperationException($"'{aggregate.FullName}' requires a method for '{operation}'.");
        }

        return DomainTypeInspector.GetOperation(aggregate, name!, isStatic: false, payload);
    }

    private static bool IsRoute(string? route) =>
        Regex.IsMatch(
            route ?? string.Empty,
            @"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*\z",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
}
