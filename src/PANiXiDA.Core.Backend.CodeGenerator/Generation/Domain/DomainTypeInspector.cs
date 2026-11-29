using System.Reflection;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

internal static class DomainTypeInspector
{
    internal const string AggregateRootType = "PANiXiDA.Core.Domain.AggregateRoots.AggregateRoot`1";
    internal const string EntityType = "PANiXiDA.Core.Domain.Entities.Entity`1";
    internal const string CreateMethodName = "Create";
    internal const string IdPropertyName = "Id";
    internal const string ValuePropertyName = "Value";

    private const string EntityInterface = "PANiXiDA.Core.Domain.Entities.IEntity";
    private const string ResultType = "PANiXiDA.Core.ResultPattern.Result";
    private const string GenericResultType = ResultType + "`1";

    internal static Type GetAggregate(Assembly domainAssembly, ResourceTarget target)
    {
        var aggregate = domainAssembly.GetType(target.Aggregate);
        if (aggregate is not { IsPublic: true, IsClass: true, IsAbstract: false, IsGenericType: false })
        {
            throw new InvalidOperationException(
                $"'{target.Aggregate}' must be a public concrete aggregate in '{target.Project.ProjectFile}'.");
        }

        return aggregate;
    }

    internal static Type GetChildEntity(Type aggregate, string collectionName)
    {
        var collection = aggregate.GetProperty(collectionName, BindingFlags.Instance | BindingFlags.Public);
        var entities = collection is { GetMethod.IsPublic: true }
            ? GetEntityElements(collection.PropertyType)
            : [];
        if (entities is not [{ IsPublic: true, IsClass: true, IsAbstract: false, IsGenericType: false } entity])
        {
            throw new InvalidOperationException(
                $"'{aggregate.FullName}.{collectionName}' must be a public collection of child entities.");
        }

        return entity;
    }

    internal static Type GetId(Type entity, string baseTypeName)
    {
        var baseType = entity.BaseType!;
        if (!baseType.IsGenericType
            || baseType.GetGenericTypeDefinition().FullName != baseTypeName)
        {
            var baseName = baseTypeName == AggregateRootType ? "AggregateRoot" : "Entity";
            throw new InvalidOperationException($"'{entity.FullName}' must derive from {baseName}<TId>.");
        }

        var id = baseType.GetGenericArguments()[0];
        if (id.Namespace != entity.Namespace
            || id.GetProperty(ValuePropertyName)?.PropertyType != typeof(Guid)
            || FindFactory(id, [typeof(Guid)], allowNullableResult: false) is null)
        {
            throw new InvalidOperationException(
                $"'{entity.FullName}' requires a typed Guid ID in the same namespace with Value and Create(Guid).");
        }

        return id;
    }

    internal static string? FindParentForeignKey(Type entity, Type parentId, NullabilityInfoContext nullability)
    {
        var candidates = entity.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(property => property.PropertyType == parentId
                && property.GetMethod is { IsPublic: true }
                && property.GetIndexParameters().Length == 0
                && nullability.Create(property).ReadState != NullabilityState.Nullable)
            .ToArray();
        return candidates.FirstOrDefault(property => property.Name == parentId.Name)?.Name
            ?? (candidates.Length == 1 ? candidates[0].Name : null);
    }

    internal static bool IsEntity(Type type) => type.GetInterface(EntityInterface) is not null;

    internal static Type[] GetEntityElements(Type type) =>
        [.. type.GetInterfaces().Prepend(type)
            .Where(candidate => candidate.IsGenericType
                && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(candidate => candidate.GetGenericArguments()[0])
            .Where(IsEntity)
            .Distinct()];

    internal static MethodInfo GetOperation(Type aggregate, string name, bool isStatic, Type? payload)
    {
        var flags = BindingFlags.Public | BindingFlags.DeclaredOnly;
        flags |= isStatic ? BindingFlags.Static : BindingFlags.Instance;
        var methods = aggregate.GetMethods(flags)
            .Where(method => method.Name == name
                && !method.IsGenericMethod
                && MatchesResult(method.ReturnType, payload))
            .ToArray();
        return methods.Length == 1
            ? methods[0]
            : throw new InvalidOperationException(
                $"'{aggregate.FullName}' requires exactly one public '{name}' method with the expected Result type.");
    }

    internal static MethodInfo? FindFactory(Type type, Type[] argumentTypes, bool allowNullableResult)
    {
        var factory = type.GetMethod(CreateMethodName, BindingFlags.Public | BindingFlags.Static, argumentTypes);
        return factory is not null && MatchesResult(factory.ReturnType, type, allowNullableResult) ? factory : null;
    }

    internal static bool MatchesResult(Type type, Type? payload, bool allowNullableResult = false)
    {
        if (payload is null)
        {
            return type.FullName == ResultType;
        }

        if (!IsGenericResult(type))
        {
            return false;
        }

        var result = type.GetGenericArguments()[0];
        return result == payload || (allowNullableResult && Nullable.GetUnderlyingType(result) == payload);
    }

    private static bool IsGenericResult(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition().FullName == GenericResultType;
}
