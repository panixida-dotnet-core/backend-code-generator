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
    string Table,
    string ReadNavigation,
    bool RequiresReadTableMapping,
    IReadOnlyList<CodeField> ParentRequiredFields,
    string? CreateMethod,
    string? UpdateMethod,
    string? UpdateIdParameter,
    string? DeleteMethod)
{
    public bool RequiresReadForeignKeyMapping =>
        !string.Equals(ForeignKey, ReadNavigation + "Id", StringComparison.OrdinalIgnoreCase);
}
