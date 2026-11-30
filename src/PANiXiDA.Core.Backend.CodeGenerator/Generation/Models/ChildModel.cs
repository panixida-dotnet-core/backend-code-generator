using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record ChildModel(
    string ParentDomain,
    string ParentFeature,
    string ParentResource,
    string ParentId,
    string? ForeignKey,
    string RouteId,
    string Collection,
    string Entity,
    string ReadNavigation,
    string? CreateMethod,
    string? UpdateMethod,
    string? UpdateIdParameter,
    string? DeleteMethod)
{
    public bool RequiresReadForeignKeyMapping =>
        !string.Equals(ForeignKey, ReadNavigation + DomainTypeInspector.IdPropertyName, StringComparison.OrdinalIgnoreCase);
}
