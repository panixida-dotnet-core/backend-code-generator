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
    private static readonly string[] s_importedEfTypeNames =
    [
        "AutoTransactionBehavior", "BackingFieldAttribute", "ChangeTrackerExtensions", "ChangeTrackingStrategy",
        "CheckConstraintBuilder", "CollectionCollectionBuilder", "CollectionNavigationBuilder", "ColumnBuilder",
        "CommentAttribute", "ComplexCollectionBuilder", "ComplexCollectionTypePropertyBuilder",
        "ComplexPropertiesConfigurationBuilder", "ComplexPropertyBuilder", "ComplexTypeDiscriminatorBuilder",
        "ComplexTypePrimitiveCollectionBuilder", "ComplexTypePropertyBuilder", "ConventionSetBuilder",
        "DataBuilder", "DbContext", "DbContextId", "DbContextOptions", "DbContextOptionsBuilder",
        "DbFunctionAttribute", "DbFunctionBuilder", "DbFunctionBuilderBase", "DbFunctionParameterBuilder",
        "DbFunctions", "DbFunctionsExtensions", "DbLoggerCategory", "DbUpdateConcurrencyException",
        "DbUpdateException", "DeleteBehavior", "DeleteBehaviorAttribute", "DiscriminatorBuilder", "EF",
        "EFExtensions", "ElementTypeBuilder", "EntityFrameworkQueryableExtensions", "EntityState",
        "EntityTypeBuilder", "EntityTypeConfigurationAttribute", "ExecutionStrategyExtensions",
        "IConventionAnnotatableBuilder", "IConventionCheckConstraintBuilder", "IConventionComplexPropertyBuilder",
        "IConventionComplexTypeBuilder", "IConventionComplexTypeDiscriminatorBuilder",
        "IConventionDbFunctionBuilder", "IConventionDbFunctionParameterBuilder", "IConventionDiscriminatorBuilder",
        "IConventionElementTypeBuilder", "IConventionEntityTypeBuilder",
        "IConventionEntityTypeMappingFragmentBuilder", "IConventionForeignKeyBuilder", "IConventionIndexBuilder",
        "IConventionKeyBuilder", "IConventionModelBuilder", "IConventionNavigationBuilder",
        "IConventionOwnedEntityTypeBuilder", "IConventionPropertyBuilder",
        "IConventionRelationalPropertyOverridesBuilder", "IConventionSequenceBuilder",
        "IConventionServicePropertyBuilder", "IConventionSkipNavigationBuilder",
        "IConventionStoredProcedureBuilder", "IConventionStoredProcedureParameterBuilder",
        "IConventionStoredProcedureResultColumnBuilder", "IConventionTriggerBuilder", "IConventionTypeBaseBuilder",
        "IndexAttribute", "IndexBuilder", "InvertibleRelationshipBuilderBase", "KeyBuilder", "KeylessAttribute",
        "LTree", "ModelBuilder", "ModelConfigurationBuilder", "ModelCreationDependencies",
        "NamingConventionsExtensions", "NavigationBuilder", "NpgsqlAggregateDbFunctionsExtensions",
        "NpgsqlAlterDatabaseOperationExtensions", "NpgsqlCubeDbFunctionsExtensions",
        "NpgsqlDatabaseFacadeExtensions", "NpgsqlDatabaseModelExtensions",
        "NpgsqlDbContextOptionsBuilderExtensions", "NpgsqlDbFunctionsExtensions",
        "NpgsqlEntityTypeBuilderExtensions", "NpgsqlEntityTypeExtensions",
        "NpgsqlFullTextSearchDbFunctionsExtensions", "NpgsqlFullTextSearchLinqExtensions",
        "NpgsqlFuzzyStringMatchDbFunctionsExtensions", "NpgsqlIndexBuilderExtensions", "NpgsqlIndexExtensions",
        "NpgsqlJsonDbFunctionsExtensions", "NpgsqlMigrationBuilderExtensions", "NpgsqlModelBuilderExtensions",
        "NpgsqlModelExtensions", "NpgsqlMultirangeDbFunctionsExtensions", "NpgsqlNetworkDbFunctionsExtensions",
        "NpgsqlPropertyBuilderExtensions", "NpgsqlPropertyExtensions", "NpgsqlRangeDbFunctionsExtensions",
        "NpgsqlTrigramsDbFunctionsExtensions", "NpgsqlTsRankingNormalization", "ObservableCollectionExtensions",
        "OwnedAttribute", "OwnedEntityTypeBuilder", "OwnedNavigationBuilder", "OwnedNavigationSplitTableBuilder",
        "OwnedNavigationSplitViewBuilder", "OwnedNavigationStoredProcedureBuilder", "OwnedNavigationTableBuilder",
        "OwnedNavigationTableValuedFunctionBuilder", "OwnedNavigationViewBuilder", "OwnershipBuilder",
        "ParameterTranslationMode", "PrecisionAttribute", "PrimaryKeyAttribute", "PrimitiveCollectionBuilder",
        "PropertiesConfigurationBuilder", "PropertyAccessMode", "PropertyBaseExtensions", "PropertyBuilder",
        "QuerySplittingBehavior", "QueryTrackingBehavior", "ReferenceCollectionBuilder",
        "ReferenceNavigationBuilder", "ReferenceReferenceBuilder", "RelationalComplexCollectionBuilderExtensions",
        "RelationalComplexCollectionTypePropertyBuilderExtensions", "RelationalComplexPropertyBuilderExtensions",
        "RelationalComplexPropertyExtensions", "RelationalComplexTypePrimitiveCollectionBuilderExtensions",
        "RelationalComplexTypePropertyBuilderExtensions", "RelationalDatabaseFacadeExtensions",
        "RelationalDbFunctionsExtensions", "RelationalElementTypeBuilderExtensions",
        "RelationalElementTypeExtensions", "RelationalEntityTypeBuilderExtensions",
        "RelationalEntityTypeExtensions", "RelationalForeignKeyBuilderExtensions", "RelationalForeignKeyExtensions",
        "RelationalIndexBuilderExtensions", "RelationalIndexExtensions", "RelationalKeyBuilderExtensions",
        "RelationalKeyExtensions", "RelationalModelBuilderExtensions", "RelationalModelExtensions",
        "RelationalOwnedNavigationBuilderExtensions", "RelationalPrimitiveCollectionBuilderExtensions",
        "RelationalPropertiesConfigurationBuilderExtensions", "RelationalPropertyBuilderExtensions",
        "RelationalPropertyExtensions", "RelationalQueryableExtensions", "RelationalTriggerBuilderExtensions",
        "RelationalTriggerExtensions", "RelationalTypeBaseExtensions",
        "RelationalTypeMappingConfigurationBuilderExtensions", "RelationshipBuilderBase", "SaveChangesEventArgs",
        "SaveChangesFailedEventArgs", "SavedChangesEventArgs", "SavingChangesEventArgs", "SequenceBuilder",
        "SplitTableBuilder", "SplitViewBuilder", "StoredProcedureBuilder", "StoredProcedureParameterBuilder",
        "StoredProcedureResultColumnBuilder", "TableBuilder", "TableExpressionExtensions", "TableTriggerBuilder",
        "TableValuedFunctionBuilder", "TriggerBuilder", "TypeMappingConfigurationBuilder", "UnicodeAttribute",
        "ViewBuilder", "ViewColumnBuilder", "WarningBehavior",
    ];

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
            .Concat(s_importedEfTypeNames)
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
