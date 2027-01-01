using System.Text.Json.Nodes;

namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed class ReadRepositoryTests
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
        repositories.Length.ShouldBe(4);
        foreach (var file in repositories)
        {
            var source = backend.Read(file.Path);
            var isVariantRepository = Path.GetFileName(file.Path).Contains("ProductVariants", StringComparison.Ordinal);
            source.Contains(".Read.GetDetails;", StringComparison.Ordinal).ShouldBe(details);
            source.Contains("GetByIdAsync(", StringComparison.Ordinal).ShouldBe(details);
            source.Contains(".Read.GetList;", StringComparison.Ordinal).ShouldBe(list);
            source.Contains("GetPagedListAsync(", StringComparison.Ordinal).ShouldBe(list);
            source.Contains("ProductVariantsFilter filter,", StringComparison.Ordinal).ShouldBe(list && isVariantRepository);
            source.Contains("ProductsFilter filter,", StringComparison.Ordinal).ShouldBe(list && !isVariantRepository);
        }

        var repository = repositories.Single(file => Path.GetFileName(file.Path) == "ProductVariantsReadRepository.cs");
        repository.Path.ShouldEndWith(Path.Combine("Products", "Read", "ProductVariantsReadRepository.cs"));
        var contract = repositories.Single(file => Path.GetFileName(file.Path) == "IProductVariantsReadRepository.cs");
        contract.Path.ShouldEndWith(Path.Combine("Products", "Abstractions", "IProductVariantsReadRepository.cs"));
        backend.Read(contract.Path).ShouldContain($"namespace {ScratchBackend.ModuleName}.Application.Products.Abstractions;");
        if (list)
        {
            var productRepository = repositories.Single(file => Path.GetFileName(file.Path) == "ProductsReadRepository.cs");
            var productSource = backend.Read(productRepository.Path);
            productSource.ShouldContain("matchExpression: product.Kind");
            productSource.ShouldContain("matchExpression: product.Description ?? string.Empty");
            productSource.ShouldContain("|| EF.Functions.ILike(");
            productSource.ShouldNotContain("matchExpression: product.Name");
            backend.Read(repository.Path).ShouldContain("matchExpression: productVariant.Sku");
            var childList = files.Single(file => Path.GetFileName(file.Path) == "ProductVariantListItemReadModel.cs");
            backend.Read(childList.Path).ShouldNotContain("Sku");
        }

        await backend.BuildLayerAsync("Infrastructure");
    }

    [Fact(DisplayName = "Add separate read repositories for collections of an existing aggregate")]
    public async Task AddsRepositoriesForMultipleChildren()
    {
        using var backend = new ScratchBackend();
        var productPath = $"{ScratchBackend.DomainDirectory}/Products/Product.cs";
        const string entities = ScratchBackend.DomainDirectory + "/Products/Entities";
        foreach (var suffix in new[] { ".cs", "Id.cs" })
        {
            var variant = backend.Read($"{entities}/ProductVariants/ProductVariant{suffix}")
                .Replace("ProductVariant", "AlternateProductVariant", StringComparison.Ordinal);
            backend.Write($"{entities}/AlternateProductVariants/AlternateProductVariant{suffix}", variant);
        }

        var product = backend.Read(productPath).Replace(
            "    public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();",
            """
                private readonly List<AlternateProductVariant> _alternateVariants = [];

                public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();
                public IReadOnlyCollection<AlternateProductVariant> AlternateVariants => _alternateVariants.AsReadOnly();
            """,
            StringComparison.Ordinal);
        product = $"using {ScratchBackend.ModuleName}.Domain.Products.Entities.AlternateProductVariants;\n{product}";
        backend.Write(productPath, product);
        var aggregateFiles = await backend.RunAsync(ScratchBackend.Job("IReadRepository", "ReadRepository", "ReadDbModel"));
        var aggregateRepository = aggregateFiles.Single(file => Path.GetFileName(file.Path) == "ProductsReadRepository.cs");
        var originalRepositorySource = backend.Read(aggregateRepository.Path);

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

        var files = await backend.RunAsync(job);
        var models = ScratchBackend.Job("ReadDbModel");
        models["overwriteExisting"] = true;
        models["models"]![0]!["children"] = children.DeepClone();
        var readDbModel = (await backend.RunAsync(models)).Single();

        backend.Read(aggregateRepository.Path).ShouldBe(originalRepositorySource);
        foreach (var (feature, resource) in new[]
        {
            ("ProductVariants", "ProductVariant"),
            ("ProductAlternateVariants", "AlternateProductVariant")
        })
        {
            var repository = files.Single(file => Path.GetFileName(file.Path) == feature + "ReadRepository.cs");
            var repositorySource = backend.Read(repository.Path);
            repositorySource.ShouldContain($"EfReadRepository<ModuleReadDbContext, Guid, {resource}ReadDbModel>(dbContext)");
            repositorySource.ShouldContain("GetByIdAsync(");
            repositorySource.ShouldContain("GetPagedListAsync(");
        }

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
            source.ShouldNotContain("GetPagedListAsync(");
        }
        var readDbModel = files.Single(file => Path.GetFileName(file.Path) == "ProductReadDbModel.cs");
        backend.Read(readDbModel.Path).ShouldNotContain("Variants");
        await backend.BuildLayerAsync("Application");
    }

    [Theory(DisplayName = "Generate filter artifacts independently and use search only for text projections")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GeneratesFiltersIndependentlyOfListArtifacts(bool hasSearchFields)
    {
        using var backend = new ScratchBackend();
        var filters = hasSearchFields ? ScratchBackend.Job("Filter") : ScratchBackend.Job("Filter", "FilterValidator");
        var list = ScratchBackend.Job(
            "IReadRepository", "ListItemReadModel", "GetListQuery", "GetListQueryValidator", "GetListHandler",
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
}
