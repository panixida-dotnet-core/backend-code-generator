using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed partial class ReadRepositoryTests
{
    [Theory(DisplayName = "Generate only supported read operations for aggregates and child entities")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task GeneratesOnlyAvailableOperations(bool details, bool list)
    {
        using var backend = new ScratchBackend();
        var parent = ScratchBackend.Job("IReadRepository", "ReadRepository", "ReadDbModel");
        parent["models"]![0]!.AsObject().Remove("children");
        parent["models"]![0]!["searchFields"] = new JsonArray("Kind", "Description");
        var childRepositories = ScratchBackend.Job("ChildReadDbModel", "ChildIReadRepository", "ChildReadRepository");
        childRepositories["models"]![0]!["children"]![0]!["listFields"] = new JsonArray("Id", "Stock");
        var jobs = new List<JsonObject>
        {
            parent,
            childRepositories
        };
        if (details)
        {
            var detailsJob = ScratchBackend.Job(
                "DetailsReadModel", "DetailsReadModelMapper", "ChildDetailsReadModel", "ChildDetailsReadModelMapper");
            detailsJob["models"]![0]!["children"]![0]!["listFields"] = new JsonArray("Id");
            jobs.Add(detailsJob);
        }

        if (list)
        {
            var listJob = ScratchBackend.Job(
                "ListItemReadModel", "ListItemReadModelMapper", "ListItemReadModelSorting",
                "ChildListItemReadModel", "ChildListItemReadModelMapper", "ChildListItemReadModelSorting", "Filter", "ChildFilter");
            listJob["models"]![0]!["searchFields"] = new JsonArray("Kind", "Description");
            listJob["models"]![0]!["children"]![0]!["listFields"] = new JsonArray("Id", "Stock");
            jobs.Add(listJob);
        }

        var files = await backend.RunAsync([.. jobs]);

        var repositories = files.Where(file => Path.GetFileName(file.Path).Contains("ReadRepository", StringComparison.Ordinal))
            .ToArray();
        repositories.Length.ShouldBe(2);
        foreach (var file in repositories)
        {
            var source = backend.Read(file.Path);
            source.Contains(".Read.GetDetails;", StringComparison.Ordinal).ShouldBe(details);
            source.Contains("GetByIdAsync(", StringComparison.Ordinal).ShouldBe(details);
            source.Contains("GetProductVariantByIdAsync(", StringComparison.Ordinal).ShouldBe(details);
            source.Contains(".Read.GetList;", StringComparison.Ordinal).ShouldBe(list);
            source.Contains("GetPagedListAsync(", StringComparison.Ordinal).ShouldBe(list);
            source.Contains("GetPagedProductVariantsAsync(", StringComparison.Ordinal).ShouldBe(list);
            source.Contains("ProductVariantsFilter filter,", StringComparison.Ordinal).ShouldBe(list);
            source.Contains("ProductsFilter filter,", StringComparison.Ordinal).ShouldBe(list);
        }

        var repository = repositories.Single(file => Path.GetFileName(file.Path) == "ProductsReadRepository.cs");
        repository.Path.ShouldEndWith(Path.Combine("Products", "Read", "ProductsReadRepository.cs"));
        var contract = repositories.Single(file => Path.GetFileName(file.Path) == "IProductsReadRepository.cs");
        contract.Path.ShouldEndWith(Path.Combine("Products", "Abstractions", "IProductsReadRepository.cs"));
        backend.Read(contract.Path).ShouldContain($"namespace {ScratchBackend.ModuleName}.Application.Products.Abstractions;");
        if (list)
        {
            var source = backend.Read(repository.Path);
            source.ShouldContain("matchExpression: product.Kind");
            source.ShouldContain("matchExpression: product.Description ?? string.Empty");
            source.ShouldContain("|| EF.Functions.ILike(");
            source.ShouldNotContain("matchExpression: product.Name");
            source.ShouldContain("matchExpression: productVariant.Sku");
            var childList = files.Single(file => Path.GetFileName(file.Path) == "ProductVariantListItemReadModel.cs");
            backend.Read(childList.Path).ShouldNotContain("Sku");
        }

        await backend.BuildLayerAsync("Infrastructure");
    }

    [Fact(DisplayName = "Regenerate the aggregate read repository for multiple child collections")]
    public async Task AddsRepositoriesForMultipleChildren()
    {
        using var backend = new ScratchBackend();
        var productPath = $"{ScratchBackend.DomainDirectory}/Products/Product.cs";
        const string variants = ScratchBackend.DomainDirectory + "/Products/Entities/ProductVariants";
        backend.Write($"{variants}/AlternateProductVariant.cs", ProductVariantNameRegex().Replace(
            backend.Read($"{variants}/ProductVariant.cs"), "AlternateProductVariant"));
        var product = backend.Read(productPath).Replace(
            "public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();",
            """
            public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();
                public IReadOnlyCollection<AlternateProductVariant> AlternateVariants => [];
            """,
            StringComparison.Ordinal);
        backend.Write(productPath, product);
        var aggregateFiles = await backend.RunAsync(ScratchBackend.Job("IReadRepository", "ReadRepository", "ReadDbModel"));
        var aggregateRepository = aggregateFiles.Single(file => Path.GetFileName(file.Path) == "ProductsReadRepository.cs");
        var job = ScratchBackend.Job(
            "ChildReadDbModel", "ChildIReadRepository", "ChildReadRepository",
            "ChildDetailsReadModel", "ChildDetailsReadModelMapper",
            "ChildListItemReadModel", "ChildListItemReadModelMapper", "ChildListItemReadModelSorting",
            "ChildFilter", "ChildFilterValidator");
        var children = job["models"]![0]!["children"]!.AsArray();
        var alternate = children[0]!.DeepClone().AsObject();
        alternate["collection"] = "AlternateVariants";
        alternate["route"] = "alternate-variants";
        children.Add(alternate);
        var collision = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));
        collision.Message.ShouldContain("overwriteExisting is false");
        job["overwriteExisting"] = true;

        var files = await backend.RunAsync(job);
        var models = ScratchBackend.Job("ReadDbModel");
        models["overwriteExisting"] = true;
        models["models"]![0]!["children"] = children.DeepClone();
        var readDbModel = (await backend.RunAsync(models)).Single();

        files.Count(file => Path.GetFileName(file.Path).EndsWith("ReadRepository.cs", StringComparison.Ordinal))
            .ShouldBe(2);
        var repository = backend.Read(aggregateRepository.Path);
        repository.ShouldContain("GetProductVariantByIdAsync(");
        repository.ShouldContain("GetAlternateProductVariantByIdAsync(");
        repository.ShouldContain("GetPagedProductVariantsAsync(");
        repository.ShouldContain("GetPagedProductAlternateVariantsAsync(");

        var source = backend.Read(readDbModel.Path);
        source.ShouldContain("ICollection<ProductVariantReadDbModel> Variants");
        source.ShouldContain("ICollection<AlternateProductVariantReadDbModel> AlternateVariants");
        await backend.BuildLayerAsync("Infrastructure");
    }

    [Fact(DisplayName = "Use existing read models and omit read models deleted by another job")]
    public async Task UsesReadModelsThatRemainInTheRepository()
    {
        using var backend = new ScratchBackend();
        await backend.RunAsync(ScratchBackend.Job(
            "DetailsReadModel", "ListItemReadModel", "ChildReadDbModel", "ChildDetailsReadModel", "ChildListItemReadModel"));
        var delete = ScratchBackend.Job("ListItemReadModel", "ChildReadDbModel", "ChildListItemReadModel");
        delete["deleteGenerated"] = true;

        var files = await backend.RunAsync(ScratchBackend.Job("IReadRepository", "ChildIReadRepository", "ReadDbModel"), delete);

        foreach (var file in files.Where(file => Path.GetFileName(file.Path).EndsWith("ReadRepository.cs", StringComparison.Ordinal)))
        {
            var source = backend.Read(file.Path);
            source.ShouldContain("GetByIdAsync(");
            source.ShouldContain("GetProductVariantByIdAsync(");
            source.ShouldNotContain("GetPagedListAsync(");
            source.ShouldNotContain("GetPagedProductVariantsAsync(");
        }
        var readDbModel = files.Single(file => Path.GetFileName(file.Path) == "ProductReadDbModel.cs");
        backend.Read(readDbModel.Path).ShouldNotContain("Variants");
        await backend.BuildLayerAsync("Application");
    }

    [Fact(DisplayName = "Delete legacy child repositories without removing the shared aggregate repository")]
    public async Task DeletesLegacyChildRepositories()
    {
        using var backend = new ScratchBackend();
        var generated = await backend.RunAsync(ScratchBackend.Job("IReadRepository", "ReadRepository"));
        var legacyFiles = generated.Select(file => file.Path.Replace(
            "ProductsReadRepository.cs", "ProductVariantsReadRepository.cs", StringComparison.Ordinal)).ToArray();
        foreach (var path in legacyFiles)
        {
            backend.Write(path, "// Legacy child repository");
        }
        var job = ScratchBackend.Job("ChildIReadRepository", "ChildReadRepository");
        job["deleteGenerated"] = true;

        var removed = await backend.RunAsync(job);

        removed.Select(file => file.Path).ShouldBe(legacyFiles, ignoreOrder: true);
        removed.ShouldAllBe(file => file.Action == GeneratedFileAction.Deleted);
        generated.ShouldAllBe(file => File.Exists(backend.FullPath(file.Path)));
    }

    [Fact(DisplayName = "Coalesce legacy and aggregate read repository jobs with matching overrides")]
    public async Task CombinesMatchingReadRepositoryOverrides()
    {
        using var backend = new ScratchBackend();
        backend.Write("tools/Generator/contract.sbn", "// {{ model.feature }} read contract");
        var aggregate = ScratchBackend.Job("IReadRepository");
        aggregate["templates"] = new JsonObject { ["IReadRepository"] = "contract.sbn" };
        aggregate["outputDirectory"] = new JsonObject { ["IReadRepository"] = "contracts" };
        var child = ScratchBackend.Job("ChildIReadRepository");
        child["templates"] = new JsonObject { ["IReadRepository"] = "contract.sbn", ["ChildIReadRepository"] = "contract.sbn" };
        child["outputDirectory"] = new JsonObject { ["ChildIReadRepository"] = "contracts" };

        var file = (await backend.RunAsync(aggregate, child)).Single();

        file.Path.ShouldBe(Path.Combine("contracts", "IProductsReadRepository.cs"));
        backend.Read(file.Path).TrimEnd().ShouldBe("// Products read contract");
    }

    [Fact(DisplayName = "Reject conflicting aggregate and legacy repository overrides in one job")]
    public async Task RejectsConflictingReadRepositoryOverrides()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("IReadRepository", "ChildIReadRepository");
        job["templates"] = new JsonObject { ["IReadRepository"] = "root.sbn", ["ChildIReadRepository"] = "child.sbn" };

        var error = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        error.Message.ShouldContain("conflicting overrides");
    }

    [Theory(DisplayName = "Reject incompatible jobs for the same aggregate read repository")]
    [InlineData("""{"outputDirectory":{"ChildIReadRepository":"other"}}""")]
    [InlineData("""{"overwriteExisting":true}""")]
    [InlineData("""{"templates":{"ChildIReadRepository":"other.sbn"}}""")]
    public async Task RejectsConflictingReadRepositoryJobs(string settings)
    {
        using var backend = new ScratchBackend();
        var aggregate = ScratchBackend.Job("IReadRepository");
        var child = ScratchBackend.Job("ChildIReadRepository");
        foreach (var (key, value) in JsonNode.Parse(settings)!.AsObject())
        {
            child[key] = value?.DeepClone();
        }

        var error = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(aggregate, child));

        error.Message.ShouldContain("conflicting read repository jobs");
        Directory.EnumerateFiles(backend.Root, "IProductsReadRepository.cs", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Theory(DisplayName = "Generate filter artifacts independently and use search only for text projections")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GeneratesFiltersIndependentlyOfListArtifacts(bool hasSearchFields)
    {
        using var backend = new ScratchBackend();
        var filters = hasSearchFields ? ScratchBackend.Job("Filter") : ScratchBackend.Job("Filter", "FilterValidator");
        var list = ScratchBackend.Job(
            "ListItemReadModel", "GetListQuery", "GetListQueryValidator",
            "Endpoints", "GetListEndpoint", "GetListMapper", "ListItemResponse");
        if (hasSearchFields)
        {
            list["generatedFiles"]!.AsArray().Add("GetRequest");
            filters["models"]![0]!["listFields"] = new JsonArray("Id");
            list["models"]![0]!["listFields"] = new JsonArray("Id");
        }
        else
        {
            filters["models"]![0]!.AsObject().Remove("searchFields");
            list["models"]![0]!["searchFields"] = new JsonArray();
        }

        var filterFiles = await backend.RunAsync(filters);
        var listFiles = await backend.RunAsync(list);

        var filter = filterFiles.Single(file => Path.GetFileName(file.Path) == "ProductsFilter.cs");
        backend.Read(filter.Path).ShouldContain(hasSearchFields
            ? "public sealed record ProductsFilter(string? Search = null) : IFilter;"
            : "public sealed record ProductsFilter : IFilter;");
        filterFiles.Any(file => Path.GetFileName(file.Path) == "ProductsFilterValidator.cs").ShouldBe(!hasSearchFields);
        var validator = listFiles.Single(file => Path.GetFileName(file.Path) == "GetProductsListQueryValidator.cs");
        var source = backend.Read(validator.Path);
        source.Contains("RuleFor(query => query.Filter)", StringComparison.Ordinal).ShouldBe(hasSearchFields);
        source.ShouldNotContain("ProductsFilterValidator");

        var mapper = listFiles.Single(file => Path.GetFileName(file.Path) == "GetProductsListMapper.cs");
        var mapperSource = backend.Read(mapper.Path);
        mapperSource.ShouldContain("partial GetProductsListQuery ToQuery(");
        mapperSource.Contains("GetProductsRequest request", StringComparison.Ordinal).ShouldBe(hasSearchFields);
        mapperSource.ShouldContain(hasSearchFields ? "GetProductsListQuery.Filter" : "GetProductsListQuery.PaginationParameters");
        await backend.BuildLayerAsync("Presentation");
    }

    [Fact(DisplayName = "Generate a repository interface in a custom directory without an Application project")]
    public async Task SupportsCustomRepositoryDirectoriesWithoutApplication()
    {
        using var backend = new ScratchBackend();
        var module = ScratchBackend.ModuleName;
        File.Delete(backend.FullPath($"Modules/Module/{module}.Application/{module}.Application.csproj"));
        var job = ScratchBackend.Job("IReadRepository");
        job["outputDirectory"] = new JsonObject { ["IReadRepository"] = "output" };

        var files = await backend.RunAsync(job);

        var source = backend.Read(files.Single().Path);
        source.ShouldNotContain(".Read.GetDetails;");
        source.ShouldNotContain(".Read.GetList;");
    }

    [GeneratedRegex(@"\bProductVariant\b")]
    private static partial Regex ProductVariantNameRegex();
}
