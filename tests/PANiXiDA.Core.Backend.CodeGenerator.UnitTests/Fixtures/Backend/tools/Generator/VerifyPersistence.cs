using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Organization.Product.Module.Application.Products.Abstractions;
using Organization.Product.Module.Domain.Products;
using Organization.Product.Module.Domain.Products.Entities.ProductVariants;
using Organization.Product.Module.Domain.Products.Enumerations;
using Organization.Product.Module.Domain.Products.ValueObjects;
using Organization.Product.Module.Infrastructure.Persistence.Core;
using Organization.Product.Module.Infrastructure.Persistence.Features.Products.Read;
using Organization.Product.Module.Infrastructure.Persistence.Features.Products.Read.DbModels;
using Organization.Product.Module.Infrastructure.Persistence.Features.Products.Read.GetDetails;
using Organization.Product.Module.Infrastructure.Persistence.Features.Products.Read.GetList;

const string connection = "Host=localhost;Database=code_generator_fixture";
using var write = new ModuleWriteDbContext(
    new DbContextOptionsBuilder<ModuleWriteDbContext>()
        .UseNpgsql(connection)
        .UseSnakeCaseNamingConvention()
        .Options,
    []);
using var read = new ModuleReadDbContext(new DbContextOptionsBuilder<ModuleReadDbContext>()
    .UseNpgsql(connection)
    .UseSnakeCaseNamingConvention()
    .Options);

VerifyChildRelationship();
VerifyReadRepositoryRegistration();
VerifyVariantChanges();
VerifyColumn<Product, ProductReadDbModel>(nameof(ProductReadDbModel.ListPriceAmount), "list_price_amount", nullable: true);
VerifyColumn<Product, ProductReadDbModel>(nameof(ProductReadDbModel.ListPriceCurrency), "list_price_currency", nullable: true);
VerifyColumn<ProductVariant, ProductVariantReadDbModel>(nameof(ProductVariantReadDbModel.PriceAmount), "price_amount", nullable: false);
VerifyColumn<ProductVariant, ProductVariantReadDbModel>(nameof(ProductVariantReadDbModel.PriceCurrency), "price_currency", nullable: false);
VerifyColumn<ProductVariant, ProductVariantReadDbModel>(nameof(ProductVariantReadDbModel.DiscountAmount), "discount_amount", nullable: true);
VerifyColumn<ProductVariant, ProductVariantReadDbModel>(nameof(ProductVariantReadDbModel.DiscountCurrency), "discount_currency", nullable: true);
Check(!write.Database.GenerateCreateScript().Contains("jsonb", StringComparison.Ordinal), "Compound values should use scalar columns.");

var rows = new[]
{
    new ProductReadDbModel
    {
        Name = "Product with a price",
        Kind = "Physical",
        ListPriceAmount = 35m,
        ListPriceCurrency = "USD",
        Variants =
        [
            new() { Sku = "sku-1", PriceAmount = 20m, PriceCurrency = "USD", DiscountAmount = 5m },
            new() { Sku = "sku-2", PriceAmount = 30m, PriceCurrency = "USD" }
        ]
    },
    new ProductReadDbModel { Name = "Product without a price", Kind = "Physical" }
}.AsQueryable();

var products = ProductDetailsReadModelMapper.ProjectTo(rows).ToArray();
Check(products[0] is { Amount: 35m, Currency: "USD" }, "The product price should come from the flat columns.");
Check(products[1] is { Amount: null, Currency: null }, "Null columns should produce null price components.");
var variantRows = rows.First().Variants.AsQueryable();
var variants = ProductVariantListItemReadModelMapper.ProjectTo(variantRows).ToArray();
Check(variants[0] is { PriceAmount: 20m, PriceCurrency: "USD" }, "The variant price should come from the flat columns.");
Check(variants[0] is { DiscountAmount: 5m, DiscountCurrency: null }, "A present discount can have a null component.");
Check(variants[1] is { DiscountAmount: null, DiscountCurrency: null }, "Absent discount columns should stay null.");
var variantDetails = ProductVariantDetailsReadModelMapper.ProjectTo(variantRows).ToArray();
Check(variantDetails[0] is { PriceAmount: 20m, PriceCurrency: "USD" }, "Variant details should preserve the required price.");
Check(variantDetails[0] is { DiscountAmount: 5m, DiscountCurrency: null }, "Variant details should preserve nullable components.");
Check(variantDetails[1] is { DiscountAmount: null, DiscountCurrency: null }, "Variant details should preserve an absent discount.");

var productSql = ProductDetailsReadModelMapper.ProjectTo(read.Set<ProductReadDbModel>()).ToQueryString();
var variantQuery = read.Set<ProductVariantReadDbModel>().Where(variant => variant.ProductId == Guid.Empty);
const string search = "sku";
var variantProjection = ProductVariantListItemReadModelMapper.ProjectTo(
    variantQuery.Where(variant => EF.Functions.ILike(matchExpression: variant.Sku, pattern: $"%{search.Trim()}%")));
var variantSql = ProductVariantListItemReadModelSorting.ApplySorting(
        variantProjection, SortingParameters.Descending("Sku"))
    .Skip(2).Take(2).ToQueryString();
var variantDetailsSql = ProductVariantDetailsReadModelMapper.ProjectTo(
        variantQuery.Where(variant => variant.Id == Guid.Empty))
    .Take(1).ToQueryString();
Check(productSql.Contains("list_price_amount", StringComparison.Ordinal), "The product projection should select its component columns.");
Check(!productSql.Contains("product_variants", StringComparison.Ordinal), "The product projection should stay flat.");
Check(variantSql.Contains("discount_amount", StringComparison.Ordinal), "The child projection should select its component columns.");
Check(variantSql.Contains("FROM product_variants", StringComparison.Ordinal)
    && variantSql.Contains("WHERE", StringComparison.Ordinal)
    && variantSql.Contains(".product_id", StringComparison.Ordinal)
    && variantSql.Contains("ILIKE", StringComparison.Ordinal)
    && variantSql.Contains(".sku DESC", StringComparison.Ordinal)
    && variantSql.Contains("LIMIT", StringComparison.Ordinal)
    && variantSql.Contains("OFFSET", StringComparison.Ordinal)
    && !variantSql.Contains("JOIN", StringComparison.Ordinal),
    $"The child list should filter, sort and page without joining the aggregate. {variantSql}");
Check(variantDetailsSql.Contains("discount_amount", StringComparison.Ordinal)
    && variantDetailsSql.Contains("FROM product_variants", StringComparison.Ordinal)
    && variantDetailsSql.Contains("WHERE", StringComparison.Ordinal)
    && variantDetailsSql.Contains(".product_id", StringComparison.Ordinal)
    && variantDetailsSql.Contains("AND", StringComparison.Ordinal)
    && !variantDetailsSql.Contains("JOIN", StringComparison.Ordinal),
    $"The child details should filter by parent and child IDs without joining the aggregate. {variantDetailsSql}");

void VerifyReadRepositoryRegistration()
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:PostgreSqlConnectionString"] = connection
        })
        .Build();
    var services = new ServiceCollection();
    services.AddPostgreSqlReadEfRepository<ModuleReadDbContext>(configuration);
    using var provider = services.BuildServiceProvider();
    using var scope = provider.CreateScope();
    Check(scope.ServiceProvider.GetRequiredService<IProductsReadRepository>() is ProductsReadRepository,
        "The aggregate read repository should be resolved through its contract.");
    Check(scope.ServiceProvider.GetRequiredService<IProductVariantsReadRepository>() is ProductVariantsReadRepository,
        "The child read repository should be resolved through its own contract.");
}

void VerifyChildRelationship()
{
    var writeChild = write.Model.GetEntityTypes().Single(entity => entity.ClrType == typeof(ProductVariant));
    var readChild = read.Model.GetEntityTypes().Single(entity => entity.ClrType == typeof(ProductVariantReadDbModel));
    var relationship = writeChild.GetForeignKeys().Single();
    Check(!relationship.IsOwnership && relationship.IsRequired && relationship.DeleteBehavior == DeleteBehavior.Cascade,
        "Variants should have a required relationship with cascade deletion in the write model.");
    var readRelationship = readChild.GetForeignKeys().Single();
    Check(!readRelationship.IsOwnership && readRelationship.IsRequired
        && readRelationship.DependentToPrincipal?.Name == nameof(ProductVariantReadDbModel.Product),
        "Variants should use the Product navigation of a regular required relationship in the read model.");
    Check(writeChild.GetIndexes().Any(index => index.Properties.SequenceEqual(relationship.Properties)),
        "The write model should index the foreign key.");
    Check(write.Set<Product>().ToQueryString().Contains("product_variants", StringComparison.Ordinal),
        "Loading the aggregate should include its variants.");
    foreach (var child in new[] { writeChild, readChild })
    {
        var table = StoreObjectIdentifier.Create(child, StoreObjectType.Table)!.Value;
        var foreignKey = child.GetForeignKeys().Single().Properties.Single();
        Check(foreignKey.PropertyInfo is not null && foreignKey.GetColumnName(table) == "product_id",
            "The foreign key should use the CLR ProductId property and map to product_id.");
        Check(child.FindPrimaryKey()!.Properties.Select(property => property.GetColumnName(table))
            .SequenceEqual(["id"]), "Id should be the only primary key column in both models.");
    }
}

void VerifyVariantChanges()
{
    var product = Product.Create(ProductName.Create("Product").Value, ProductKind.Physical, null, null).Value;
    var price = Money.Create(10m, "USD").Value;
    var stock = InventoryStock.Create(1).Value;
    var existingId = product.AddVariant(ProductSku.Create("sku-1").Value, price, stock).Value;
    var existing = product.Variants.Single();
    write.Attach(product);

    product.RemoveVariant(existingId);
    product.AddVariant(ProductSku.Create("sku-2").Value, price, stock);
    write.Update(product);
    write.ChangeTracker.DetectChanges();

    Check(write.Entry(existing).State == EntityState.Deleted, "Removing a variant should mark it as deleted.");
    Check(write.Entry(product.Variants.Single()).State == EntityState.Added, "Adding a variant should mark it as added.");
}

void VerifyColumn<TWrite, TRead>(string property, string column, bool nullable)
{
    var writeEntity = write.Model.GetEntityTypes().Single(entity => entity.ClrType == typeof(TWrite));
    var readEntity = read.Model.GetEntityTypes().Single(entity => entity.ClrType == typeof(TRead));
    var store = StoreObjectIdentifier.Create(writeEntity, StoreObjectType.Table)!.Value;
    var readStore = StoreObjectIdentifier.Create(readEntity, StoreObjectType.Table)!.Value;
    Check(store == readStore, $"Read and write entities must use the same table. Write {store}, read {readStore}.");
    var writeColumn = write.Model.GetRelationalModel().FindTable(store.Name, store.Schema)!.FindColumn(column);
    Check(writeColumn?.IsNullable == nullable, $"Expected column {column} with nullable = {nullable}.");
    var readProperty = readEntity.FindProperty(property);
    Check(readProperty?.GetColumnName(readStore) == column && readProperty.IsNullable == nullable,
        $"Read property {property} must map to column {column} with nullable = {nullable}.");
}

static void Check(bool condition, string error)
{
    if (!condition)
    {
        throw new InvalidOperationException(error);
    }
}
