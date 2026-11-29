using System.Reflection;

using PANiXiDA.Core.Backend.CodeGenerator.Configuration;
using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;
using PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;
using PANiXiDA.Core.Backend.CodeGenerator.UnitTests.Domain.Models;

namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed class ResourceModelTests
{
    private static readonly DomainProject s_project = new("Samples.Catalog.Domain.csproj",
        "PANiXiDA.Core.Backend.CodeGenerator.UnitTests", "UnitTests");

    [Fact(DisplayName = "Ignore identity, navigation properties, indexers, and properties without two accessors")]
    public void ReadsOnlyWritableScalarFields()
    {
        var target = Target(nameof(ValidRoot));

        var model = ResourceModelFactory.Create(typeof(ValidRoot).Assembly, target, Settings(target));

        model.Fields.Select(field => field.Name).ShouldBe([nameof(ValidRoot.Count)]);
    }

    [Theory(DisplayName = "Reject unsupported aggregate types and ID shapes")]
    [InlineData("MissingRoot", "public concrete aggregate")]
    [InlineData(nameof(InternalRoot), "public concrete aggregate")]
    [InlineData(nameof(StructRoot), "public concrete aggregate")]
    [InlineData(nameof(AbstractRoot), "public concrete aggregate")]
    [InlineData("GenericRoot`1", "public concrete aggregate")]
    [InlineData(nameof(UnrelatedRoot), "derive from AggregateRoot")]
    [InlineData(nameof(WrongBaseRoot), "derive from AggregateRoot")]
    [InlineData(nameof(ForeignIdRoot), "typed Guid ID")]
    [InlineData(nameof(WrongValueRoot), "typed Guid ID")]
    [InlineData(nameof(MissingValueRoot), "typed Guid ID")]
    [InlineData(nameof(MissingFactoryRoot), "typed Guid ID")]
    [InlineData(nameof(MissingUpdateRoot), "expected Result type")]
    public void RejectsInvalidAggregate(string type, string message)
    {
        var target = Target(type);

        var error = Should.Throw<InvalidOperationException>(() =>
            ResourceModelFactory.Create(typeof(ValidRoot).Assembly, target, Settings(target)));

        error.Message.ShouldContain(message);
    }

    [Fact(DisplayName = "Read projections do not require unused write operations")]
    public void ReadsAggregateWithoutUpdateOperation()
    {
        var target = Target(nameof(MissingUpdateRoot));

        var model = ResourceModelFactory.Create(
            typeof(ValidRoot).Assembly, target, Settings(target), includeCreate: false, includeUpdate: false);

        model.CreateFields.ShouldBeEmpty();
        model.UpdateFields.ShouldBeEmpty();
        model.DetailsFields.Select(field => field.Name).ShouldContain("Id");
    }

    [Theory(DisplayName = "Require a lowercase segment for an aggregate route")]
    [InlineData(null)]
    [InlineData("Products/Children")]
    public void RejectsInvalidRootRoutes(string? route)
    {
        var target = Target(nameof(ValidRoot));

        var error = Should.Throw<InvalidOperationException>(() =>
            ResourceModelFactory.Create(typeof(ValidRoot).Assembly, target, Settings(target) with { Route = route! }));

        error.Message.ShouldContain("lowercase, single-segment");
    }

    [Theory(DisplayName = "Reject invalid child collections and write contracts")]
    [InlineData("Missing", "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.WriteOnlyVariants), "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.Scalars), "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.Hidden), "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.StructChildren), "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.AbstractChildren), "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.GenericChildren), "roots", "variants", "AddVariant", "public collection")]
    [InlineData(nameof(ValidRoot.AggregateChildren), "roots", "variants", "AddVariant", "derive from Entity")]
    [InlineData(nameof(ValidRoot.ReservedChildren), "roots", "variants", "AddVariant", "reserved for the generated association")]
    [InlineData(nameof(ValidRoot.Variants), "Roots", "variants", "AddVariant", "lowercase route segments")]
    [InlineData(nameof(ValidRoot.Variants), "roots", "Variants", "AddVariant", "lowercase route segments")]
    [InlineData(nameof(ValidRoot.Variants), "roots", "variants", null, "requires a method")]
    public void RejectsInvalidChildren(string collection, string rootRoute, string childRoute, string? method, string message)
    {
        var parent = Target(nameof(ValidRoot));
        var settings = new ChildSettings(collection, childRoute, ["Id"], ["Id"], method, "UpdateVariant", "RemoveVariant");

        var error = Should.Throw<InvalidOperationException>(() =>
        {
            var (target, entity) = parent.ForChild(typeof(ValidRoot), settings);
            ResourceModelFactory.CreateChild(parent, target, (typeof(ValidRoot), entity), rootRoute, settings, ["ChildCreateHandler"]);
        });

        error.Message.ShouldContain(message);
    }

    [Fact(DisplayName = "Describe a child query without requiring write methods")]
    public void SupportsReadOnlyChildren()
    {
        var parent = Target(nameof(ValidRoot));
        var settings = new ChildSettings(nameof(ValidRoot.Variants), "variants", ["Id"], ["Id"]);
        var (target, entity) = parent.ForChild(typeof(ValidRoot), settings);

        var child = ResourceModelFactory.CreateChild(parent, target, (typeof(ValidRoot), entity),
            "roots", settings, ["ChildGetListHandler"]);

        child.Resource.ShouldBe(entity.Name);
        child.Route.ShouldBe("roots/{validrootid:guid}/variants");
        child.CreateFields.ShouldBeEmpty();
        child.UpdateFields.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Use application variable names that do not shadow parameters or value object results")]
    public void AvoidsHandlerVariableCollisions()
    {
        var target = Target(nameof(ValidRoot));
        var model = ResourceModelFactory.Create(typeof(ValidRoot).Assembly, target, Settings(target)) with
        {
            Resource = "Command",
            Feature = "Query",
            CreateFields = [new CodeField("Command", "string", false, null, null, false) { BindsDomainValue = true }]
        };
        var readModel = model with { Resource = "CancellationToken" };

        model.AggregateVariable.ShouldBe("commandAggregate1");
        (model with { Resource = "DeleteResult" }).AggregateVariable.ShouldBe("deleteResultAggregate1");
        (model with { Resource = "QueryRepository" }).AggregateVariable.ShouldBe("queryRepositoryAggregate1");
        model.CreateResultVariable.ShouldBe("commandResultCreated1");
        model.ListVariable.ShouldBe("queryPage1");
        readModel.DetailsVariable.ShouldBe("cancellationTokenReadModel1");
        (readModel with { Resource = "QueryReadRepository" }).DetailsVariable.ShouldBe("queryReadRepositoryReadModel1");
        (readModel with { Resource = "Await" }).DetailsVariable.ShouldBe("@await");
    }

    [Theory(DisplayName = "Use legal read repository lambda parameters without shadowing local names")]
    [InlineData("DbContext", "dbContextRow1")]
    [InlineData("Query", "queryRow1")]
    [InlineData("Filter", "filterRow1")]
    [InlineData("ParentId", "parentIdRow1")]
    [InlineData("String", "@string")]
    [InlineData("Await", "await")]
    public void AvoidsReadRepositoryLambdaParameterCollisions(string resource, string expected)
    {
        var target = Target(nameof(ValidRoot));
        var model = ResourceModelFactory.Create(typeof(ValidRoot).Assembly, target, Settings(target)) with
        {
            Resource = resource
        };

        model.ReadRepositoryLambdaParameter.ShouldBe(expected);
    }

    [Fact(DisplayName = "Resolve an unambiguous readable, non-nullable CLR parent key by its type")]
    public void FindsParentForeignKey()
    {
        var nullability = new NullabilityInfoContext();

        DomainTypeInspector.FindParentForeignKey(typeof(ForeignKeyCandidates), typeof(string), nullability)
            .ShouldBe(nameof(ForeignKeyCandidates.OwnerId));
        DomainTypeInspector.FindParentForeignKey(typeof(AmbiguousForeignKeys), typeof(string), nullability)
            .ShouldBeNull();
        DomainTypeInspector.FindParentForeignKey(typeof(NamedForeignKey), typeof(string), nullability)
            .ShouldBe(nameof(NamedForeignKey.String));
    }

    [Theory(DisplayName = "Keep the same snake_case columns for write complex properties and flat read properties")]
    [InlineData("ListPrice", "Amount", "ListPriceAmount", "list_price_amount")]
    [InlineData("VAT", "USD", "VAT_USD", "vat_usd")]
    [InlineData("Tier2", "Amount", "Tier2_Amount", "tier2_amount")]
    [InlineData("Exchange", "ISOCode", "ExchangeISOCode", "exchange_iso_code")]
    public void PreservesSnakeCaseColumnBoundaries(string field, string name, string property, string column)
    {
        var component = new StorageComponent(new ValueComponent(name, "decimal", "value"), field, false);

        component.PropertyName.ShouldBe(property);
        component.ColumnName.ShouldBe(column);
    }

    private static ResourceTarget Target(string type) => new(s_project, "Models", type);

    private static ResourceSettings Settings(ResourceTarget target) => new(target.Aggregate, "roots", ["Id"], ["Id"], null);

    private sealed class ForeignKeyCandidates
    {
        public int Count { get; set; }
        public string OwnerId { get; set; } = string.Empty;
        public string? OptionalOwnerId { get; set; }
        public string PrivateGetter { private get; set; } = string.Empty;
        public string this[int index] => index.ToString();
    }

    private sealed class AmbiguousForeignKeys
    {
        public string OwnerId { get; set; } = string.Empty;
        public string OtherId { get; set; } = string.Empty;
    }

    private sealed class NamedForeignKey
    {
        public string String { get; set; } = string.Empty;
        public string OtherId { get; set; } = string.Empty;
    }
}
