using System.Text.Json.Nodes;

namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed class GenerationTests
{
    [Fact(DisplayName = "Generate and compile all aggregate and child CRUD files using only embedded templates")]
    public async Task GeneratesFullCrud()
    {
        using var backend = new ScratchBackend();

        var files = await backend.RunAsync(ScratchBackend.Job());

        files.Count.ShouldBe(88);
        files.Select(file => file.Path).Distinct().Count().ShouldBe(files.Count);
        files.ShouldAllBe(file => file.Action == GeneratedFileAction.Created);
        var code = files.Select(file => backend.Read(file.Path)).ToArray();
        code.ShouldAllBe(source => !source.StartsWith("// Scaffolded by CodeGenerator for ", StringComparison.Ordinal));
        foreach (var source in code)
        {
            var lines = source.Split('\n');
            var namespaceIndex = Array.FindIndex(lines, line => line.StartsWith("namespace ", StringComparison.Ordinal));
            namespaceIndex.ShouldBeGreaterThanOrEqualTo(0);
            lines.Skip(namespaceIndex + 1).ShouldNotContain(line => line.StartsWith("using ", StringComparison.Ordinal));
        }

        foreach (var operation in new[] { "Create", "Update", "Delete" })
        {
            ReadGenerated($"{operation}ProductHandler.cs").ShouldContain(", IRequireTransaction");
            ReadGenerated($"{operation}ProductVariantHandler.cs").ShouldContain(", IRequireTransaction");
        }

        code.ShouldContain(source => source.Contains("var productResult = DomainAggregate.Create(", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("var product = await productsRepository.GetByIdAsync(", StringComparison.Ordinal)
            && source.Contains("productsRepository.Update(product);", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("productsRepository.Delete(product);", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("var nameResult =", StringComparison.Ordinal)
            && source.Contains("ProductName.Create(", StringComparison.Ordinal)
            && source.Contains("ProductKind.Create(", StringComparison.Ordinal)
            && source.Contains("ProductDescription.Create(", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ProductSku.Create(", StringComparison.Ordinal)
            && source.Contains("command.Sku", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ProductKind.Create", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("Money.Create(", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("listPrice: listPriceResult.Value", StringComparison.Ordinal));
        foreach (var operation in new[] { "Create", "Update" })
        {
            var aggregateHandler = files.Single(file => Path.GetFileName(file.Path) == $"{operation}ProductHandler.cs");
            var childHandler = files.Single(file => Path.GetFileName(file.Path) == $"{operation}ProductVariantHandler.cs");
            var aggregateSource = backend.Read(aggregateHandler.Path).ReplaceLineEndings("\n");
            aggregateSource.ShouldContain($"using DomainAggregate = {ScratchBackend.Product};");
            aggregateSource.ShouldContain($"using {ScratchBackend.ModuleName}.Domain.Products.ValueObjects;");
            aggregateSource.ShouldContain("var nameResult = ProductName.Create(command.Name);");
            aggregateSource.ShouldContain("var descriptionResult = ProductDescription.Create(command.Description);");
            aggregateSource.ShouldContain("amount: command.Amount,");
            aggregateSource.ShouldContain("currency: command.Currency);");
            aggregateSource.ShouldContain("name: nameResult.Value,");
            aggregateSource.ShouldNotContain("@amount:");
            aggregateSource.ShouldNotContain("@name:");
            aggregateSource.ShouldNotContain("global::");
            aggregateSource.ShouldContain(";\n\nnamespace ");
            aggregateSource.ShouldContain(
                "Result.Combine(\n            nameResult,\n            kindResult,\n            descriptionResult,\n            listPriceResult);");
            var childSource = backend.Read(childHandler.Path).ReplaceLineEndings("\n");
            childSource.ShouldContain($"using {ScratchBackend.ModuleName}.Domain.Products.ValueObjects;");
            childSource.ShouldContain("var parentIdResult = ProductId.Create(command.ParentId);");
            childSource.ShouldContain("var skuResult = ProductSku.Create(command.Sku);");
            childSource.ShouldContain("amount: command.Amount,");
            childSource.ShouldContain("currency: command.Currency);");
            childSource.ShouldNotContain("@amount:");
            childSource.ShouldNotContain("global::");
            childSource.ShouldContain(";\n\nnamespace ");
            childSource.ShouldNotContain("using DomainAggregate");
            var idResults = operation == "Create"
                ? "parentIdResult,"
                : "parentIdResult,\n            idResult,";
            childSource.ShouldContain(
                $"Result.Combine(\n            {idResults}\n            skuResult,\n            priceResult,\n            stockResult);");
            childSource.IndexOf("Result.Combine(", StringComparison.Ordinal)
                .ShouldBeLessThan(childSource.IndexOf("productsRepository.GetByIdAsync(", StringComparison.Ordinal));
            childSource.ShouldContain("productsRepository.Update(product);");
            childSource.ShouldNotContain("product.Variants.Any(");
            childSource.ShouldNotContain("if (priceResult.IsFailure)");

            var aggregateCommand = ReadGenerated($"{operation}ProductCommand.cs");
            aggregateCommand.ShouldContain("decimal? Amount,");
            aggregateCommand.ShouldContain("string? Currency)");
            aggregateCommand.ShouldNotContain("ListPriceValue");
            var childCommand = ReadGenerated($"{operation}ProductVariantCommand.cs");
            childCommand.ShouldContain("decimal Amount,");
            childCommand.ShouldContain("string Currency,");
            childCommand.ShouldNotContain("PriceValue");
            var aggregateRequest = ReadGenerated($"{operation}ProductRequest.cs");
            aggregateRequest.ShouldContain("decimal? Amount,");
            aggregateRequest.ShouldContain("string? Currency)");
            aggregateRequest.ShouldNotContain("ListPriceValue");
            var childRequest = ReadGenerated($"{operation}ProductVariantRequest.cs");
            childRequest.ShouldContain("decimal Amount,");
            childRequest.ShouldContain("string Currency,");
            childRequest.ShouldNotContain("PriceValue");
            childRequest.ShouldNotContain("ParentId");
        }
        code.ShouldContain(source => source.Contains("var productVariantIdResult = product.AddVariant(", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("var updateResult = product.UpdateVariant(", StringComparison.Ordinal));
        var childDelete = ReadGenerated("DeleteProductVariantHandler.cs").ReplaceLineEndings("\n");
        const string deleteValidation = "Result.Combine(\n            parentIdResult,\n            idResult);";
        childDelete.ShouldContain(deleteValidation);
        childDelete.IndexOf(deleteValidation, StringComparison.Ordinal)
            .ShouldBeLessThan(childDelete.IndexOf("productsRepository.GetByIdAsync(", StringComparison.Ordinal));
        childDelete.ShouldNotContain("product.Variants.Any(");
        childDelete.ShouldContain("var deleteResult = product.RemoveVariant(idResult.Value);");
        childDelete.ShouldContain("if (deleteResult.IsSuccess)\n        {\n            productsRepository.Update(product);");
        childDelete.ShouldContain("return deleteResult;");
        code.ShouldContain(source => source.Contains("var product = await productsReadRepository.GetByIdAsync(", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("var products = await productsReadRepository.GetPagedListAsync(", StringComparison.Ordinal));
        ReadGenerated("GetProductVariantDetailsHandler.cs").ShouldContain(
            "var productVariant = await productVariantsReadRepository.GetByIdAsync(");
        var variantListHandler = ReadGenerated("GetProductVariantsListHandler.cs");
        variantListHandler.ShouldContain("IProductsReadRepository productsReadRepository,");
        variantListHandler.ShouldContain("IProductVariantsReadRepository productVariantsReadRepository)");
        variantListHandler.ShouldContain("productsReadRepository.ExistsByIdAsync(query.ParentId, cancellationToken)");
        variantListHandler.ShouldContain("var productVariants = await productVariantsReadRepository.GetPagedListAsync(");
        var variantRepository = ReadGenerated("ProductVariantsReadRepository.cs");
        variantRepository.ShouldContain("EfReadRepository<ModuleReadDbContext, Guid, ProductVariantReadDbModel>(dbContext)");
        variantRepository.ShouldContain("ProductVariantDetailsReadModelMapper.ProjectTo(query)");
        variantRepository.ShouldContain(
            "Query.Where(productVariant =>\n            productVariant.ProductId == parentId && productVariant.Id == id)");
        variantRepository.ShouldContain(".FirstOrDefaultAsync(cancellationToken)");
        variantRepository.ShouldContain("Query.Where(productVariant => productVariant.ProductId == parentId)");
        variantRepository.ShouldContain("GetPagedResultAsync<");
        variantRepository.ShouldContain("ProductVariantListItemReadModelMapper,");
        variantRepository.ShouldContain("ProductVariantListItemReadModelSorting>(");
        variantRepository.ShouldNotContain("_readDbContext");
        variantRepository.ShouldNotContain("LongCountAsync(");
        code.ShouldContain(source => source.Contains(
            "IReadModelMapper<Guid, ProductVariantReadDbModel, ProductVariantListItemReadModel>", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains(
            "IReadModelMapper<Guid, ProductVariantReadDbModel, ProductVariantDetailsReadModel>", StringComparison.Ordinal));
        var productDetailsMapper = ReadGenerated("ProductDetailsReadModelMapper.cs");
        productDetailsMapper.ShouldContain("partial IQueryable<ProductDetailsReadModel> ProjectTo(");
        productDetailsMapper.ShouldContain("private static partial ProductDetailsReadModel ToReadModel(");
        productDetailsMapper.ShouldContain("nameof(ProductDetailsReadModel.Amount)");
        var variantDetailsMapper = ReadGenerated("ProductVariantDetailsReadModelMapper.cs");
        variantDetailsMapper.ShouldContain("partial IQueryable<ProductVariantDetailsReadModel> ProjectTo(");
        variantDetailsMapper.ShouldNotContain("SelectMany");
        variantDetailsMapper.ShouldNotContain("ProjectVariants");
        variantDetailsMapper.ShouldContain("query);\n\n    private static partial ProductVariantDetailsReadModel ToReadModel(");
        variantDetailsMapper.ShouldNotContain("new ProductVariantDetailsReadModel\n");
        ReadGenerated("ProductDetailsReadModel.cs").ShouldContain("""
            public sealed record ProductDetailsReadModel(
                Guid Id,
                string Name,
                string Kind,
                string? Description,
                decimal? Amount,
                string? Currency) : IReadModel;
            """.ReplaceLineEndings("\n"));
        foreach (var modelName in new[] { "ProductVariantDetailsReadModel", "ProductVariantListItemReadModel" })
        {
            ReadGenerated($"{modelName}.cs").ShouldContain(
                $$"""
                public sealed record {{modelName}}(
                    Guid Id,
                    string Sku,
                    decimal PriceAmount,
                    string PriceCurrency,
                    decimal? DiscountAmount,
                    string? DiscountCurrency,
                    int Stock) : IReadModel;
                """.ReplaceLineEndings("\n"));
        }
        files.ShouldContain(file => file.Path.EndsWith(
            Path.Combine("Products", "Common", "Filters", "ProductsFilter.cs"), StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("public sealed record ProductsFilter(string? Search = null) : IFilter;", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("public sealed class ProductsFilterValidator : AbstractValidator<ProductsFilter>;", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains(".SetValidator(new ProductsFilterValidator())", StringComparison.Ordinal));
        ReadGenerated("GetProductsRequest.cs").ShouldContain("internal sealed record GetProductsRequest(string? Search = null);");
        ReadGenerated("GetProductVariantsRequest.cs").ShouldContain("internal sealed record GetProductVariantsRequest(string? Search = null);");
        code.ShouldContain(source => source.Contains("[AsParameters] GetProductsRequest request,", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("[AsParameters] GetProductVariantsRequest request,", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("[MapPropertyFromSource(nameof(GetProductsListQuery.Filter))]",
            StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("[MapPropertyFromSource(nameof(GetProductVariantsListQuery.Filter))]",
            StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("filter: query.Filter,", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ApplyFilter(Query, filter)", StringComparison.Ordinal)
            && source.Contains("matchExpression: product.Name", StringComparison.Ordinal)
            && source.Contains("pattern:", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("query = ApplyFilter(query, filter);", StringComparison.Ordinal)
            && source.Contains("matchExpression: productVariant.Sku", StringComparison.Ordinal)
            && !source.Contains("Variants = parent.Variants", StringComparison.Ordinal));
        var productsRepository = ReadGenerated("ProductsReadRepository.cs");
        productsRepository.ShouldNotContain("ProductVariantListItemReadModelMapper");
        productsRepository.ShouldNotContain("matchExpression: product.Kind");
        productsRepository.ShouldContain("query = query.Where(product =>");
        variantRepository.ShouldContain("query = query.Where(productVariant =>");
        foreach (var repository in new[] { productsRepository, variantRepository })
        {
            repository.ShouldContain("if (!string.IsNullOrWhiteSpace(filter.Search))");
            repository.ShouldContain("pattern: $\"%{filter.Search.Trim()}%\"");
            repository.ShouldNotContain("containsPatternCharacters");
        }

        code.ShouldContain(source => source.Contains("products/{productid:guid}/variants", StringComparison.Ordinal));
        var productConfiguration = ReadGenerated("ProductConfiguration.cs");
        productConfiguration.ShouldContain("AuditableEntityConfiguration<DomainAggregate>");
        productConfiguration.ShouldContain($"using DomainAggregate = {ScratchBackend.Product};");
        productConfiguration.ShouldContain($"using {ScratchBackend.ModuleName}.Domain.Products.ValueObjects;");
        productConfiguration.ShouldContain($"using {ScratchBackend.ModuleName}.Domain.Products.Enumerations;");
        productConfiguration.ShouldContain(".HasMaxLength(ProductName.MaxLength)");
        productConfiguration.ShouldContain("ProductKind.Create(value).Value");
        productConfiguration.ShouldContain("builder.Property(product => product.Name)");
        productConfiguration.ShouldContain("name => name.Value,");
        productConfiguration.ShouldContain("description => description!.Value,");
        productConfiguration.ShouldContain("value => ProductDescription.Create(value).Value)");
        productConfiguration.ShouldNotContain(".HasConversion<");
        productConfiguration.ShouldNotContain("value == null");
        productConfiguration.ShouldContain("builder.ComplexProperty(");
        productConfiguration.ShouldContain("product => product.ListPrice,");
        productConfiguration.ShouldNotContain("listPrice.IsRequired(");
        productConfiguration.ReplaceLineEndings("\n").ShouldContain(
            "listPrice.Property(component => component.Currency)\n                    .IsRequired();");
        productConfiguration.ShouldContain("builder.HasMany(product => product.Variants)");
        productConfiguration.ShouldContain(".HasForeignKey(productVariant => productVariant.ProductId)");
        productConfiguration.ShouldContain(".OnDelete(DeleteBehavior.Cascade)");
        productConfiguration.ShouldContain("builder.Navigation(product => product.Variants)");
        productConfiguration.ShouldContain(".AutoInclude();");
        productConfiguration.ShouldNotContain("global::");
        var variantConfiguration = ReadGenerated("ProductVariantConfiguration.cs");
        variantConfiguration.ShouldContain($"using {ScratchBackend.ModuleName}.Domain.Products.ValueObjects;");
        variantConfiguration.ShouldContain("IEntityTypeConfiguration<ProductVariant>");
        variantConfiguration.ShouldNotContain("RelationshipConfiguration");
        variantConfiguration.ShouldNotContain("HasMany(");
        variantConfiguration.ShouldNotContain("AutoInclude(");
        variantConfiguration.ShouldNotContain("using DomainAggregate");
        variantConfiguration.ShouldContain("builder.HasKey(productVariant => productVariant.Id);");
        variantConfiguration.ShouldContain("productId => productId.Value,");
        variantConfiguration.ShouldContain("sku => sku.Value,");
        variantConfiguration.ShouldContain("ProductSku.Create(value).Value");
        variantConfiguration.ShouldNotContain(".HasConversion<");
        variantConfiguration.ShouldContain("builder.ComplexProperty(");
        variantConfiguration.ShouldContain("productVariant => productVariant.Price,");
        variantConfiguration.ShouldContain("productVariant => productVariant.Discount,");
        variantConfiguration.ShouldNotContain("price.IsRequired(");
        variantConfiguration.ShouldNotContain("discount.IsRequired(");
        variantConfiguration.ReplaceLineEndings("\n").ShouldContain(
            "discount.Property(component => component.Currency)\n                    .IsRequired(required: false);");
        variantConfiguration.ShouldNotContain("IConventionEntityType");
        variantConfiguration.ShouldNotContain("fromDataAnnotation");
        var productReadDbModel = ReadGenerated("ProductReadDbModel.cs");
        productReadDbModel.ShouldContain("public sealed class ProductReadDbModel : AuditableReadDbModel<Guid>");
        productReadDbModel.ShouldContain(
            """
            {
                public string Name { get; set; } = string.Empty;
                public string Kind { get; set; } = string.Empty;
                public string? Description { get; set; }
                public decimal? ListPriceAmount { get; set; }
                public string? ListPriceCurrency { get; set; }

                public ICollection<ProductVariantReadDbModel> Variants { get; set; } = [];
            }
            """.ReplaceLineEndings("\n"));
        productReadDbModel.ShouldNotContain("required ");
        var variantReadDbModel = ReadGenerated("ProductVariantReadDbModel.cs");
        variantReadDbModel.ShouldContain("public sealed class ProductVariantReadDbModel : ReadDbModel<Guid>");
        variantReadDbModel.ShouldNotContain("class ProductReadDbModel");
        variantReadDbModel.ShouldNotContain("required ");
        variantReadDbModel.ShouldNotContain("[Owned]");
        variantReadDbModel.ShouldNotContain("[PrimaryKey(");
        variantReadDbModel.ShouldNotContain("[ForeignKey(");
        variantReadDbModel.ShouldNotContain("[Table(");
        variantReadDbModel.ShouldNotContain("ToTable(");
        variantReadDbModel.ShouldNotContain("public Guid Id");
        variantReadDbModel.ShouldContain(
            """
            {
                public Guid ProductId { get; set; }
                public string Sku { get; set; } = string.Empty;
                public decimal PriceAmount { get; set; }
                public string PriceCurrency { get; set; } = string.Empty;
                public decimal? DiscountAmount { get; set; }
                public string? DiscountCurrency { get; set; }
                public int Stock { get; set; }

                public ProductReadDbModel? Product { get; set; }
            }
            """.ReplaceLineEndings("\n"));
        variantConfiguration.ShouldNotContain("global::");
        code.ShouldContain(source => source.Contains(".RequireAuthorization();", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("DeleteProductMapper.ToCommand(id: id)", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("partial DeleteProductCommand ToCommand(Guid id);", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("partial DeleteProductVariantCommand ToCommand(Guid parentId, Guid id);",
            StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("partial GetProductVariantDetailsQuery ToQuery(Guid parentId, Guid id);",
            StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ProductDetailsReadModel readModel);", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ProductVariantDetailsReadModel readModel);", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ProductDetailsMapper.ToResponse(readModel: readModel)", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("ProductVariantDetailsMapper.ToResponse(readModel: readModel)",
            StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains("routeName: new GetProductDetailsEndpoint().Name", StringComparison.Ordinal));
        code.ShouldContain(source => source.Contains(".SetValidator(new ProductVariantListItemReadModelSortingValidator())", StringComparison.Ordinal));
        code.ShouldNotContain(source => source.Contains("RuleForEach(query => query.SortingParameters.Fields)", StringComparison.Ordinal));
        code.ShouldNotContain(source => source.Contains("jsonb", StringComparison.Ordinal));
        code.ShouldNotContain(source => source.Contains(".HasColumnOrder(0)", StringComparison.Ordinal));
        code.ShouldNotContain(source => source.Contains(".HasColumnName(", StringComparison.Ordinal)
            || source.Contains("[Column(", StringComparison.Ordinal));
        ReadGenerated("ProductVariantDetailsReadModel.cs").ShouldNotContain("ProductId");
        Directory.EnumerateFiles(backend.Root, "*.sbn", SearchOption.AllDirectories).ShouldBeEmpty();

        await backend.RunLayerAsync("Infrastructure", backend.Read("tools/Generator/VerifyPersistence.cs"));
        await backend.RunLayerAsync("Presentation", backend.Read("tools/Generator/VerifyReadResponses.cs"));

        string ReadGenerated(string name) =>
            backend.Read(files.Single(file => Path.GetFileName(file.Path) == name).Path);
    }

    [Theory(DisplayName = "Use the scalar factory when available and preserve null in EF conversions")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ConvertsNullableValueObjects(bool hasScalarFactory, bool hasNullableFactory)
    {
        using var backend = new ScratchBackend();
        const string child = ScratchBackend.DomainDirectory + "/Products/Entities/ProductVariants/ProductVariant.cs";
        backend.Write(child, backend.Read(child).Replace("    public InventoryStock Stock",
            "    public StockLimit? Limit { get; private set; }\n    public InventoryStock Stock", StringComparison.Ordinal));
        var scalarFactory = hasScalarFactory
            ? "public static Result<StockLimit> Create(int value) => Result.Success(new StockLimit(value + 1));"
            : string.Empty;
        var nullableFactory = hasNullableFactory
            ? """
              public static Result<StockLimit?> Create(int? value) =>
                  Result.Success<StockLimit?>(value.HasValue ? new StockLimit(value.Value) : null);
              """
            : string.Empty;
        backend.Write(ScratchBackend.DomainDirectory + "/Products/ValueObjects/StockLimit.cs",
            $$"""
            namespace Organization.Product.Module.Domain.Products.ValueObjects;

            public readonly record struct StockLimit(int Value)
            {
                {{scalarFactory}}
                {{nullableFactory}}
            }
            """);

        var files = await backend.RunAsync(ScratchBackend.Job("Configuration", "ChildConfiguration"));

        var variantConfiguration = files.Single(file => Path.GetFileName(file.Path) == "ProductVariantConfiguration.cs");
        var source = backend.Read(variantConfiguration.Path);
        source.ShouldContain("limit => limit!.Value.Value,");
        source.ShouldContain("value => StockLimit.Create(value).Value)");
        source.ShouldNotContain(".HasConversion<");
        await backend.RunLayerAsync("Infrastructure",
            $$"""
            using Microsoft.EntityFrameworkCore;

            using Organization.Product.Module.Domain.Products;
            using Organization.Product.Module.Domain.Products.Entities.ProductVariants;
            using Organization.Product.Module.Domain.Products.ValueObjects;
            using Organization.Product.Module.Infrastructure.Persistence.Core;

            using var context = new ModuleWriteDbContext(new DbContextOptionsBuilder<ModuleWriteDbContext>()
                .UseNpgsql("Host=localhost;Database=code_generator_fixture")
                .Options, []);

            var description = ProductDescription.Create("description").Value!;
            Verify(typeof(Product), nameof(Product.Description), description, "description", description);
            Verify(typeof(ProductVariant), nameof(ProductVariant.Limit), new StockLimit(17), 17,
                new StockLimit({{(hasScalarFactory ? 18 : 17)}}));

            void Verify(Type entity, string name, object modelValue, object providerValue, object expectedReadValue)
            {
                var property = context.Model.FindEntityType(entity)!.FindProperty(name)!;
                var converter = property.GetTypeMapping().Converter!;
                if (!property.IsNullable || converter.ProviderClrType != providerValue.GetType()
                    || converter.ConvertToProvider(null) is not null || converter.ConvertFromProvider(null) is not null
                    || !Equals(converter.ConvertToProvider(modelValue), providerValue)
                    || !Equals(converter.ConvertFromProvider(providerValue), expectedReadValue))
                {
                    throw new InvalidOperationException($"Unexpected conversion for {entity.Name}.{name}.");
                }
            }
            """);
    }

    [Fact(DisplayName = "Map a child read model to its write table by convention and preserve a custom foreign key")]
    public async Task MapsChildReadModelWithCustomForeignKey()
    {
        using var backend = new ScratchBackend();
        const string child = ScratchBackend.DomainDirectory + "/Products/Entities/ProductVariants/ProductVariant.cs";
        backend.Write(child, backend.Read(child)
            .Replace("ProductId = productId;", "OwnerId = productId;", StringComparison.Ordinal)
            .Replace("public ProductId ProductId", "public ProductId OwnerId", StringComparison.Ordinal)
            .Replace("productId", "ownerId", StringComparison.Ordinal)
            .Replace("    public ProductSku Sku",
                """
                    public string? Product { get; private set; }
                #pragma warning disable PDOMAIN004, PDOMAIN005
                    public string[] Labels { get; private set; } = [];
                #pragma warning restore PDOMAIN004, PDOMAIN005
                    public ProductSku Sku
                """,
                StringComparison.Ordinal));
        const string aggregate = ScratchBackend.DomainDirectory + "/Products/Product.cs";
        backend.Write(aggregate, backend.Read(aggregate).Replace("ProductVariant.Create(productId:", "ProductVariant.Create(ownerId:",
            StringComparison.Ordinal));
        var job = ScratchBackend.Job(
            "Configuration", "ChildConfiguration", "ReadDbModel", "ChildReadDbModel", "ChildIReadRepository", "ChildReadRepository",
            "ChildDetailsReadModel", "ChildDetailsReadModelMapper");

        var files = await backend.RunAsync(job);

        var source = backend.Read(files.Single(file => Path.GetFileName(file.Path) == "ProductVariantReadDbModel.cs").Path);
        source.ShouldContain("ProductVariantReadDbModel : ReadDbModel<Guid>");
        source.ShouldContain(
            """
                public int Stock { get; set; }

                public string[] Labels { get; set; } = [];

                [ForeignKey(nameof(OwnerId))]
                public ProductReadDbModel? ParentProduct1 { get; set; }
            }
            """.ReplaceLineEndings("\n"));
        source.ShouldNotContain("ReadDbModelConfiguration");
        var repository = files.Single(file => Path.GetFileName(file.Path) == "ProductVariantsReadRepository.cs");
        backend.Read(repository.Path).ShouldContain(
            "Query.Where(productVariant =>\n            productVariant.OwnerId == parentId && productVariant.Id == id)");
        await backend.RunLayerAsync("Infrastructure", backend.Read("tools/Generator/VerifyChildReadMapping.cs"));
    }

    [Fact(DisplayName = "Group scalar and primitive collection properties without extra blank lines")]
    public async Task GroupsPrimitiveCollectionsInReadDbModels()
    {
        using var backend = new ScratchBackend();
        const string aggregate = ScratchBackend.DomainDirectory + "/Warehouses/Warehouse.cs";
        backend.Write(aggregate, "#pragma warning disable PDOMAIN004, PDOMAIN005\n" + backend.Read(aggregate)
            .Replace("    public string Name", """
                    public string[] Tags { get; private set; } = [];
                    public List<int?>? Thresholds { get; private set; }
                    public IReadOnlyCollection<string?> Aliases { get; private set; } = [];
                    public string Name
                """, StringComparison.Ordinal)
            .Replace("Update(string name)", "Update(string name, string[] tags)", StringComparison.Ordinal)
            .Replace("return Result.Success();", "Tags = tags;\n        return Result.Success();", StringComparison.Ordinal));
        var job = ScratchBackend.Job(
            "Configuration", "IRepository", "Repository", "ReadDbModel", "DetailsReadModel", "DetailsReadModelMapper",
            "UpdateCommand", "UpdateCommandValidator", "UpdateHandler");
        var model = job["models"]![0]!.AsObject();
        model["aggregate"] = $"{ScratchBackend.ModuleName}.Domain.Warehouses.Warehouse";
        model["route"] = "warehouses";
        model["detailsFields"] = new JsonArray("Id", "Name", "Tags", "Thresholds", "Aliases");
        model["listFields"] = new JsonArray("Id");
        model.Remove("children");

        var files = await backend.RunAsync(job);

        var readModel = files.Single(file => Path.GetFileName(file.Path) == "WarehouseReadDbModel.cs");
        backend.Read(readModel.Path).ShouldContain(
            """
            {
                public string Name { get; set; } = string.Empty;

                public string[] Tags { get; set; } = [];
                public List<int?>? Thresholds { get; set; }
                public IReadOnlyCollection<string?> Aliases { get; set; } = [];
            }
            """.ReplaceLineEndings("\n"));
        var command = files.Single(file => Path.GetFileName(file.Path) == "UpdateWarehouseCommand.cs");
        backend.Read(command.Path).ShouldContain("string[] Tags");

        await backend.RunLayerAsync("Infrastructure", """
            using Microsoft.EntityFrameworkCore;

            using Organization.Product.Module.Domain.Warehouses;
            using Organization.Product.Module.Infrastructure.Persistence.Core;
            using Organization.Product.Module.Infrastructure.Persistence.Features.Warehouses.Read.DbModels;

            const string connection = "Host=localhost;Database=code_generator_fixture";
            using var write = new ModuleWriteDbContext(new DbContextOptionsBuilder<ModuleWriteDbContext>()
                .UseNpgsql(connection)
                .UseSnakeCaseNamingConvention()
                .Options, []);
            using var read = new ModuleReadDbContext(new DbContextOptionsBuilder<ModuleReadDbContext>()
                .UseNpgsql(connection)
                .UseSnakeCaseNamingConvention()
                .Options);

            var writeEntity = write.Model.FindEntityType(typeof(Warehouse))!;
            var readEntity = read.Model.FindEntityType(typeof(WarehouseReadDbModel))!;
            foreach (var (name, storeType) in new[]
            {
                (nameof(Warehouse.Tags), "text[]"),
                (nameof(Warehouse.Thresholds), "integer[]"),
                (nameof(Warehouse.Aliases), "text[]")
            })
            {
                if (writeEntity.FindProperty(name)?.GetColumnType() != storeType
                    || readEntity.FindProperty(name)?.GetColumnType() != storeType)
                {
                    throw new InvalidOperationException($"Unexpected mapping for {name}.");
                }
            }
            """);
    }

    [Theory(DisplayName = "Generate aggregate relationships for planned and existing child configurations")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddsAggregateRelationshipForChildConfiguration(bool existingChildConfiguration)
    {
        using var backend = new ScratchBackend();
        var aggregate = ScratchBackend.Job("Configuration");
        var child = ScratchBackend.Job("ChildConfiguration");

        IReadOnlyList<GeneratedFile> files;
        if (existingChildConfiguration)
        {
            var childFiles = await backend.RunAsync(child);
            Path.GetFileName(childFiles.Single().Path).ShouldBe("ProductVariantConfiguration.cs");
            files = await backend.RunAsync(aggregate);
            files.Count.ShouldBe(1);
        }
        else
        {
            aggregate["models"]![0]!.AsObject().Remove("children");
            files = await backend.RunAsync(aggregate, child);
            files.Count.ShouldBe(2);
        }

        var configuration = files.Single(file => Path.GetFileName(file.Path) == "ProductConfiguration.cs");
        var source = backend.Read(configuration.Path);
        source.ShouldContain("builder.HasMany(product => product.Variants)");
        source.ShouldContain(".HasForeignKey(productVariant => productVariant.ProductId)");
        source.ShouldContain(".AutoInclude();");
    }

    [Fact(DisplayName = "Reject an optional EF complex property with no required component")]
    public async Task RequiresComponentToIdentifyOptionalComplexProperty()
    {
        using var backend = new ScratchBackend();
        const string adjustment = ScratchBackend.DomainDirectory + "/Products/ValueObjects/PriceAdjustment.cs";
        backend.Write(adjustment, backend.Read(adjustment)
            .Replace("decimal ", "decimal? ", StringComparison.Ordinal));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => backend.RunAsync(ScratchBackend.Job("ChildConfiguration")));

        exception.Message.ShouldContain(
            "Optional complex property 'Discount' requires at least one non-nullable component");
    }

    [Theory(DisplayName = "Require the parent CLR key for built-in child persistence templates")]
    [InlineData("ChildConfiguration")]
    [InlineData("ChildReadDbModel")]
    [InlineData("ChildReadRepository")]
    public async Task RequiresParentForeignKeyForChildPersistence(string artifact)
    {
        using var backend = new ScratchBackend();
        const string child = ScratchBackend.DomainDirectory + "/Products/Entities/ProductVariants/ProductVariant.cs";
        backend.Write(child, backend.Read(child).Replace(
            "    public ProductId ProductId { get; private set; }",
            """
            #pragma warning disable PDOMAIN003
                private ProductId ProductId { get; set; }
            #pragma warning restore PDOMAIN003
            """,
            StringComparison.Ordinal));

        var job = artifact == "ChildReadRepository"
            ? ScratchBackend.Job(artifact, "ChildDetailsReadModel")
            : ScratchBackend.Job(artifact);
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        exception.Message.ShouldContain("ProductVariant' requires a public non-nullable foreign-key property of type 'ProductId'");
        Directory.EnumerateFiles(backend.Root, "ProductVariantConfiguration.cs", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.EnumerateFiles(backend.Root, "ProductVariantReadDbModel.cs", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Theory(DisplayName = "Reject conflicting flat names for compound columns")]
    [InlineData("ListPriceAmount")]
    [InlineData("ListPrice_Amount")]
    public async Task RejectsConflictingCompoundColumnNames(string property)
    {
        using var backend = new ScratchBackend();
        const string path = ScratchBackend.DomainDirectory + "/Products/Product.cs";
        var domain = backend.Read(path).Replace(
            "public Money? ListPrice { get; private set; }",
            $"public Money? ListPrice {{ get; private set; }}\n    public decimal? {property} {{ get; private set; }}",
            StringComparison.Ordinal);
        backend.Write(path, domain);

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => backend.RunAsync(ScratchBackend.Job("Configuration", "ReadDbModel")));

        exception.Message.ShouldContain("Complex property 'ListPrice.Amount' conflicts");
    }

    [Fact(DisplayName = "Use the short aggregate name in write code unless the surrounding namespace or imports collide")]
    public async Task UsesWriteAggregateAliasOnlyForNameCollisions()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("IRepository", "Repository", "Configuration",
            "CreateCommand", "CreateCommandValidator", "CreateHandler",
            "UpdateCommand", "UpdateCommandValidator", "UpdateHandler");
        var models = job["models"]!.AsArray();
        models.Clear();
        (string Feature, string Aggregate, bool UseRepositoryAlias, bool UseConfigurationAlias, bool UseHandlerAlias)[] cases =
        [
            ("Warehouses", "Warehouse", false, false, false),
            ("DbContexts", "DbContext", false, true, false),
            ("PropertyBuilders", "PropertyBuilder", false, true, false),
            ("Modules", "Module", true, true, true),
            ("Files", "File", true, true, true),
            ("Equipment", "Equipment", true, true, true),
            ("Persistences", "Persistence", true, true, false)
        ];
        foreach (var (feature, aggregate, _, _, _) in cases)
        {
            if (aggregate != "Warehouse")
            {
                foreach (var suffix in new[] { ".cs", "Id.cs" })
                {
                    var source = backend.Read($"{ScratchBackend.DomainDirectory}/Warehouses/Warehouse{suffix}")
                        .Replace("Warehouses", feature, StringComparison.Ordinal)
                        .Replace("Warehouse", aggregate, StringComparison.Ordinal);
                    backend.Write($"{ScratchBackend.DomainDirectory}/{feature}/{aggregate}{suffix}", source);
                }
            }

            models.Add(new JsonObject
            {
                ["aggregate"] = $"{ScratchBackend.ModuleName}.Domain.{feature}.{aggregate}",
                ["route"] = feature.ToLowerInvariant(),
                ["detailsFields"] = new JsonArray("Id"),
                ["listFields"] = new JsonArray("Id")
            });
        }

        var files = await backend.RunAsync(job);

        foreach (var (feature, aggregate, useRepositoryAlias, useConfigurationAlias, useHandlerAlias) in cases)
        {
            var repository = files.Single(file => Path.GetFileName(file.Path) == $"{feature}Repository.cs");
            var configuration = files.Single(file => Path.GetFileName(file.Path) == $"{aggregate}Configuration.cs");
            var createHandler = files.Single(file => Path.GetFileName(file.Path) == $"Create{aggregate}Handler.cs");
            var updateHandler = files.Single(file => Path.GetFileName(file.Path) == $"Update{aggregate}Handler.cs");
            var source = backend.Read(repository.Path);
            var configurationSource = backend.Read(configuration.Path);
            var createSource = backend.Read(createHandler.Path);
            var updateSource = backend.Read(updateHandler.Path);
            createSource.ShouldNotContain("global::");
            updateSource.ShouldNotContain("global::");
            if (useRepositoryAlias)
            {
                source.ShouldContain($"using DomainAggregate = {ScratchBackend.ModuleName}.Domain.{feature}.{aggregate};");
                source.ShouldContain($"EfRepository<ModuleWriteDbContext, {aggregate}Id, DomainAggregate>");
            }
            else
            {
                source.ShouldNotContain("using DomainAggregate");
                source.ShouldContain($"EfRepository<ModuleWriteDbContext, {aggregate}Id, {aggregate}>");
            }

            if (useConfigurationAlias)
            {
                var alias = $"using DomainAggregate = {ScratchBackend.ModuleName}.Domain.{feature}.{aggregate};";
                configurationSource.ShouldContain(alias);
                configurationSource.IndexOf(alias, StringComparison.Ordinal)
                    .ShouldBeLessThan(configurationSource.IndexOf("\nnamespace ", StringComparison.Ordinal));
                configurationSource.ShouldContain("AuditableEntityConfiguration<DomainAggregate>");
            }
            else
            {
                configurationSource.ShouldNotContain("using DomainAggregate");
                configurationSource.ShouldContain($"AuditableEntityConfiguration<{aggregate}>");
            }

            if (useHandlerAlias)
            {
                createSource.ShouldContain($"using DomainAggregate = {ScratchBackend.ModuleName}.Domain.{feature}.{aggregate};");
                createSource.ShouldContain("DomainAggregate.Create(");
                updateSource.ShouldContain(".WithField(typeof(DomainAggregate).Name)");
            }
            else
            {
                createSource.ShouldNotContain("using DomainAggregate");
                createSource.ShouldContain($"{aggregate}.Create(");
                updateSource.ShouldContain($".WithField(nameof({aggregate}))");
            }
        }

        await backend.BuildLayerAsync("Infrastructure");
    }

    [Fact(DisplayName = "Compile write handlers and EF configurations with conflicting domain type names")]
    public async Task AliasesConflictingWriteHandlerTypes()
    {
        using var backend = new ScratchBackend();
        backend.Write($"{ScratchBackend.DomainDirectory}/Warehouses/Warehouse.cs", """
            namespace Organization.Product.Module.Domain.Warehouses;

            public sealed class Warehouse : AggregateRoot<WarehouseId>
            {
                private Warehouse(WarehouseId id) : base(id) { }

                public Collision.First.Amount Event { get; private set; } = default!;
                public Collision.First.Amount Builder { get; private set; } = default!;
                public Collision.Second.Amount Second { get; private set; } = default!;
                public Collision.Threading.Counter Count { get; private set; } = default!;
                public Measure? Measure { get; private set; }
                public Collision.Serialization.JsonSerializer Component { get; private set; } = default!;

                public static Result<Warehouse> Create(
                    Collision.First.Amount @event,
                    Collision.Second.Amount second,
                    Collision.Threading.Counter count,
                    Measure? measure,
                    Collision.Serialization.JsonSerializer component) =>
                    Result.Success(new Warehouse(WarehouseId.New())
                        { Event = @event, Second = second, Count = count, Measure = measure, Component = component });
            }
            """);
        backend.Write($"{ScratchBackend.DomainDirectory}/Warehouses/Measure.cs", """
            public readonly record struct Measure(int Value)
            {
                public static Result<Measure?> Create(int? value) =>
                    Result.Success<Measure?>(value is { } number ? new Measure(number) : null);
            }
            """);
        foreach (var (nameSpace, name) in new[]
                 {
                     ("Collision.First", "Amount"), ("Collision.Second", "Amount"), ("Collision.Threading", "Counter")
                 })
        {
            backend.Write($"{ScratchBackend.DomainDirectory}/Warehouses/{nameSpace}.{name}.cs", $$"""
                namespace {{nameSpace}};

                public sealed record {{name}}(int Value)
                {
                    public static Result<{{name}}> Create(int value) => Result.Success(new {{name}}(value));
                }
                """);
        }

        backend.Write($"{ScratchBackend.DomainDirectory}/Warehouses/Task.cs", "namespace Collision.Threading; public sealed class Task;");
        backend.Write($"{ScratchBackend.DomainDirectory}/Warehouses/Error.cs", "namespace Collision.First; internal sealed class Error;");
        backend.Write($"{ScratchBackend.DomainDirectory}/Warehouses/JsonSerializer.cs", """
            namespace Collision.Serialization;

            public sealed record JsonSerializer(int Amount, string Currency)
            {
                public static Result<JsonSerializer> Create(int amount, string currency) =>
                    Result.Success(new JsonSerializer(amount, currency));
            }
            """);
        const string childNamespace = ScratchBackend.ModuleName + ".Domain.Products.Entities.ProductVariants";
        const string valueObjects = ScratchBackend.ModuleName + ".Domain.Products.ValueObjects";
        backend.Write($"{ScratchBackend.DomainDirectory}/Products/ValueObjects/ProductVariantId.cs",
            $"namespace {valueObjects}; public sealed class ProductVariantId;");
        var productPath = $"{ScratchBackend.DomainDirectory}/Products/Product.cs";
        backend.Write(productPath, backend.Read(productPath)
            .Replace("ProductVariantId", $"global::{childNamespace}.ProductVariantId", StringComparison.Ordinal)
            .Replace($"UpdateVariant(global::{childNamespace}.ProductVariantId id",
                $"UpdateVariant(global::{childNamespace}.ProductVariantId @await", StringComparison.Ordinal)
            .Replace("_variants.Find(item => item.Id == id)", "_variants.Find(item => item.Id == @await)", StringComparison.Ordinal));

        var warehouseJob = ScratchBackend.Job(
            "IRepository", "Repository", "Configuration", "CreateCommand", "CreateCommandValidator", "CreateHandler");
        var warehouse = warehouseJob["models"]![0]!.AsObject();
        warehouse["aggregate"] = $"{ScratchBackend.ModuleName}.Domain.Warehouses.Warehouse";
        warehouse["route"] = "warehouses";
        warehouse["detailsFields"] = new JsonArray("Id");
        warehouse["listFields"] = new JsonArray("Id");
        warehouse.Remove("searchFields");
        var productJob = ScratchBackend.Job(
            "IRepository", "Repository", "ChildConfiguration", "ChildUpdateCommand", "ChildUpdateCommandValidator", "ChildUpdateHandler");

        var files = await backend.RunAsync(warehouseJob, productJob);
        var create = backend.Read(files.Single(file => Path.GetFileName(file.Path) == "CreateWarehouseHandler.cs").Path);
        create.ShouldContain("using DomainAmount = Collision.First.Amount;");
        create.ShouldContain("using DomainAmount2 = Collision.Second.Amount;");
        create.ShouldContain("using DomainCounter = Collision.Threading.Counter;");
        create.ShouldNotContain("using Collision.Threading;");
        create.ShouldContain("Measure.Create(command.Measure)");
        create.ShouldContain("@event: eventResult.Value");
        var update = backend.Read(files.Single(file => Path.GetFileName(file.Path) == "UpdateProductVariantHandler.cs").Path);
        update.ShouldContain($"using DomainProductVariantId = {childNamespace}.ProductVariantId;");
        update.ShouldContain("DomainProductVariantId.Create(command.Id)");
        update.ShouldContain("@await: idResult.Value");

        var configuration = backend.Read(files.Single(file => Path.GetFileName(file.Path) == "WarehouseConfiguration.cs").Path);
        configuration.ShouldContain("using DomainAmount = Collision.First.Amount;");
        configuration.ShouldContain("using DomainAmount2 = Collision.Second.Amount;");
        configuration.ShouldNotContain("Collision.Serialization");
        configuration.ShouldContain("DomainAmount.Create(value).Value");
        configuration.ShouldContain("DomainAmount2.Create(value).Value");
        configuration.ShouldContain("@event => @event.Value,");
        configuration.ShouldContain("builderValue => builderValue.Value,");
        configuration.ShouldContain("warehouse => warehouse.Component,");
        configuration.ShouldContain("component.Property(componentValue => componentValue.Amount)");
        configuration.ShouldContain("using Collision.Threading;");
        configuration.ShouldContain("Counter.Create(value).Value");
        configuration.ShouldNotContain("global::");
        var childConfiguration = backend.Read(
            files.Single(file => Path.GetFileName(file.Path) == "ProductVariantConfiguration.cs").Path);
        childConfiguration.ShouldContain($"using DomainProductVariantId = {childNamespace}.ProductVariantId;");
        childConfiguration.ShouldContain("DomainProductVariantId.Create(value).Value");

        await backend.BuildLayerAsync("Infrastructure");
    }

    [Theory(DisplayName = "Resolve key types from both domain namespaces in a standalone child configuration")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsesParentKeyTypeInChildConfiguration(bool hasConflictingType)
    {
        using var backend = new ScratchBackend();
        const string warehouse = ScratchBackend.DomainDirectory + "/Warehouses/Warehouse.cs";
        const string childSource = ScratchBackend.DomainDirectory + "/Products/Entities/ProductVariants/ProductVariant.cs";
        const string childDomain = ScratchBackend.ModuleName + ".Domain.Products.Entities.ProductVariants";
        const string parentDomain = ScratchBackend.ModuleName + ".Domain.Warehouses";
        var source = backend.Read(warehouse).Replace(
            "    public string Name",
            """
                private readonly List<ProductVariant> _variants = [];

                public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();

                public string Name
            """,
            StringComparison.Ordinal);
        backend.Write(warehouse, $"using {childDomain};\n\n{source}");
        var variant = backend.Read(childSource).Replace(
            "    public ProductId ProductId",
            "    public WarehouseId OwnerId { get; private set; }\n    public ProductId ProductId",
            StringComparison.Ordinal);
        backend.Write(childSource, $"using {parentDomain};\n\n{variant}");
        if (hasConflictingType)
        {
            backend.Write(
                $"{ScratchBackend.DomainDirectory}/Warehouses/ProductVariantId.cs",
                $"namespace {parentDomain};\n\npublic sealed class ProductVariantId;\n");
        }

        var job = ScratchBackend.Job("ChildConfiguration");
        var model = job["models"]![0]!.AsObject();
        model["aggregate"] = $"{parentDomain}.Warehouse";
        model["route"] = "warehouses";
        model["detailsFields"] = new JsonArray("Id");
        model["listFields"] = new JsonArray("Id");

        var files = await backend.RunAsync(job);

        var configuration = backend.Read(files.Single().Path);
        configuration.ShouldNotContain("using DomainAggregate");
        configuration.ShouldContain($"using {parentDomain};");
        configuration.ShouldNotContain("IEntityTypeConfiguration<Warehouse>");
        configuration.ShouldContain("IEntityTypeConfiguration<ProductVariant>");
        configuration.ShouldContain("builder.Property(productVariant => productVariant.OwnerId)");
        configuration.ShouldContain("ownerId => ownerId.Value,");
        configuration.ShouldContain("WarehouseId.Create(value).Value");
        if (hasConflictingType)
        {
            configuration.ShouldContain($"using DomainProductVariantId = {childDomain}.ProductVariantId;");
            configuration.ShouldContain("DomainProductVariantId.Create(value).Value");
        }
        else
        {
            configuration.ShouldNotContain("using DomainProductVariantId");
            configuration.ShouldContain("ProductVariantId.Create(value).Value");
        }

        await backend.BuildLayerAsync("Infrastructure");
    }

    [Fact(DisplayName = "Generate a create endpoint without a details endpoint")]
    public async Task GeneratesCreateEndpointWithoutDetails()
    {
        using var backend = new ScratchBackend();
        var files = await backend.RunAsync(ScratchBackend.Job(
            "Endpoints", "IRepository", "CreateCommand", "CreateCommandValidator", "CreateHandler",
            "CreateEndpoint", "CreateRequest", "CreateResponse", "CreateMapper"));

        var endpoint = files.Single(file => Path.GetFileName(file.Path) == "CreateProductEndpoint.cs");
        var source = backend.Read(endpoint.Path);
        source.ShouldContain("TypedResults.Created(");
        source.ShouldNotContain("GetProductDetailsEndpoint");
        await backend.BuildLayerAsync("Presentation");
    }

    [Fact(DisplayName = "Generate only the selected files across jobs and Domain projects")]
    public async Task ProcessesMultipleJobs()
    {
        using var backend = new ScratchBackend();
        const string other = "Acme.Store.Catalog";
        const string otherDomain = $"Modules/Catalog/{other}.Domain";
        foreach (var file in Directory.EnumerateFiles(backend.FullPath(ScratchBackend.DomainDirectory), "*",
                     SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(backend.FullPath(ScratchBackend.DomainDirectory), file)
                .Replace(ScratchBackend.ModuleName, other, StringComparison.Ordinal);
            var content = File.ReadAllText(file).Replace(ScratchBackend.ModuleName, other, StringComparison.Ordinal);
            backend.Write($"{otherDomain}/{relative}", content);
        }

        var first = ScratchBackend.Job("CreateCommand", "CreateHandler");
        var models = first["models"]!.AsArray();
        var warehouse = models[0]!.DeepClone().AsObject();
        warehouse["aggregate"] = $"{ScratchBackend.ModuleName}.Domain.Warehouses.Warehouse";
        warehouse["route"] = "warehouses";
        warehouse["detailsFields"] = new JsonArray("Id", "Name");
        warehouse["listFields"] = new JsonArray("Id");
        warehouse.Remove("children");
        models.Add(warehouse);

        var second = ScratchBackend.Job("CreateCommand");
        second["pathToModels"] = $"{otherDomain}/{other}.Domain.csproj";
        second["models"]![0]!["aggregate"] = $"{other}.Domain.Products.Product";
        second["outputDirectory"] = new JsonObject { ["CreateCommand"] = "output/{ModuleName}/{Feature}/{Resource}" };

        var files = await backend.RunAsync(first, second);

        files.Count.ShouldBe(5);
        files.ShouldContain(file => Path.GetFileName(file.Path) == "CreateWarehouseCommand.cs");
        var warehouseHandler = files.Single(file => Path.GetFileName(file.Path) == "CreateWarehouseHandler.cs");
        var warehouseSource = backend.Read(warehouseHandler.Path);
        warehouseSource.ShouldContain("name: command.Name");
        warehouseSource.ShouldNotContain("Result.Combine(");
        var catalogCommand = Path.Combine("output", "Catalog", "Products", "Product", "CreateProductCommand.cs");
        files.ShouldContain(file => file.Path == catalogCommand);
        files.ShouldNotContain(file => file.Path.Contains("Variants", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "Override an artifact and a bundled partial with repository files")]
    public async Task OverridesTemplates()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("CreateCommand", "UpdateCommand", "ChildConfiguration");
        job["templates"] = new JsonObject
        {
            ["CreateCommand"] = "Overrides/Create.sbn",
            ["ChildConfiguration"] = "Overrides/ChildConfiguration.sbn",
            ["DtoRecord.sbn"] = "Overrides/DtoRecord.sbn"
        };
        job["outputDirectory"] = new JsonObject { ["CreateCommand"] = "generated/{Resource}" };
        backend.Write("tools/Generator/Overrides/Create.sbn", "// Custom {{ model.resource }}\n");
        backend.Write("tools/Generator/Overrides/ChildConfiguration.sbn", "internal sealed class {{ model.child.entity }}Configuration;\n");
        backend.Write("tools/Generator/Overrides/DtoRecord.sbn", "// Local partial for {{ dto_name }}\n");

        var files = await backend.RunAsync(job);

        var commandPath = Path.Combine("generated", "Product", "CreateProductCommand.cs");
        files.ShouldContain(new GeneratedFile(commandPath, GeneratedFileAction.Created));
        backend.Read(commandPath).ShouldContain("// Custom Product");
        var update = files.Single(file => Path.GetFileName(file.Path) == "UpdateProductCommand.cs");
        backend.Read(update.Path).ShouldContain("// Local partial for UpdateProductCommand");
        var childConfiguration = files.Single(file => Path.GetFileName(file.Path) == "ProductVariantConfiguration.cs");
        backend.Read(childConfiguration.Path).ShouldContain("class ProductVariantConfiguration;");
    }

    [Theory(DisplayName = "Invalid artifact or template names fail before writing")]
    [InlineData("generatedFiles", "MissingArtifact", "Unknown generated file")]
    [InlineData("templates", "Missing.sbn", "Unknown template")]
    [InlineData("outputDirectory", "DtoRecord.sbn", "Unknown generated file")]
    public async Task RejectsUnknownNames(string setting, string name, string error)
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("CreateCommand");
        job[setting] = setting == "generatedFiles" ? new JsonArray(name) : new JsonObject { [name] = "override.sbn" };

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        exception.Message.ShouldContain(error);
        Directory.EnumerateFiles(backend.Root, "CreateProductCommand.cs", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Reject invalid Scriban without applying an earlier artifact")]
    public async Task RejectsBrokenTemplates()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("CreateCommand", "UpdateCommand");
        job["templates"] = new JsonObject { ["UpdateCommand"] = "Broken.sbn" };
        backend.Write("tools/Generator/Broken.sbn", "{{ if }}");

        await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        Directory.EnumerateFiles(backend.Root, "CreateProductCommand.cs", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.EnumerateFiles(backend.Root, "UpdateProductCommand.cs", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Reject a route shared by two aggregates before writing endpoints")]
    public async Task RejectsDuplicateRoutes()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("Endpoints");
        var model = job["models"]![0]!.DeepClone().AsObject();
        model["aggregate"] = $"{ScratchBackend.ModuleName}.Domain.Warehouses.Warehouse";
        model["detailsFields"] = new JsonArray("Id", "Name");
        model["listFields"] = new JsonArray("Id");
        job["models"]!.AsArray().Add(model);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        exception.Message.ShouldContain("route 'products'");
        Directory.EnumerateFiles(backend.Root, "*Endpoints.cs", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Child artifacts require a configured entity collection")]
    public async Task RequiresChildConfiguration()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("ChildCreateCommand");
        job["models"]![0]!.AsObject().Remove("children");

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        exception.Message.ShouldContain("requires children");
    }

    [Fact(DisplayName = "Invalid domain method shapes are reported without emitting files")]
    public async Task RejectsInvalidChildMethod()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("CreateCommand", "ChildCreateCommand");
        job["models"]![0]!["children"]![0]!["createMethod"] = "MissingMethod";

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        exception.Message.ShouldContain("MissingMethod");
        Directory.EnumerateFiles(backend.Root, "CreateProductCommand.cs", SearchOption.AllDirectories).ShouldBeEmpty();
    }
}
