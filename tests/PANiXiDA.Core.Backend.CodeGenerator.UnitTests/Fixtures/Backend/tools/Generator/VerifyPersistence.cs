using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

using Organization.Product.Module.Domain.Products;
using Organization.Product.Module.Domain.Products.Entities.ProductVariants;
using Organization.Product.Module.Domain.Products.Enumerations;
using Organization.Product.Module.Domain.Products.ValueObjects;
using Organization.Product.Module.Infrastructure.Persistence.Core;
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
Check(products[0].ListPrice is { Amount: 35m, Currency: "USD" }, "The product price should come from the flat columns.");
Check(products[1].ListPrice is null, "Null price columns should produce a null product price.");
var variants = ProductVariantListItemReadModelMapper.ProjectTo(rows).ToArray();
Check(variants[0].Price is { Amount: 20m, Currency: "USD" }, "The variant price should come from the flat columns.");
Check(variants[0].Discount is { Amount: 5m, Currency: null }, "A present discount can have a null component.");
Check(variants[1].Discount is null, "Null discount columns should produce a null discount.");
var variantDetails = ProductVariantDetailsReadModelMapper.ProjectTo(rows).ToArray();
Check(variantDetails[0].Price is { Amount: 20m, Currency: "USD" }, "Variant details should preserve the required price.");
Check(variantDetails[0].Discount is { Amount: 5m, Currency: null }, "Variant details should preserve nullable components.");
Check(variantDetails[1].Discount is null, "Variant details should preserve an absent discount.");

var query = read.Set<ProductReadDbModel>();
var productDetailsQuery = ProductDetailsReadModelMapper.ProjectTo(query);
var variantDetailsQuery = ProductVariantDetailsReadModelMapper.ProjectTo(query);
Check(!productDetailsQuery.Expression.ToString().Contains("MapListPrice(", StringComparison.Ordinal),
    "The product details projection should inline the value mapping.");
var variantDetailsExpression = variantDetailsQuery.Expression.ToString();
Check(!variantDetailsExpression.Contains("MapPrice(", StringComparison.Ordinal)
    && !variantDetailsExpression.Contains("MapDiscount(", StringComparison.Ordinal),
    "The variant details projection should inline the value mappings.");
var productSql = productDetailsQuery.ToQueryString();
var variantSql = ProductVariantListItemReadModelMapper.ProjectTo(query).ToQueryString();
var variantDetailsSql = variantDetailsQuery.ToQueryString();
Check(productSql.Contains("list_price_amount", StringComparison.Ordinal), "The product projection should select its component columns.");
Check(variantSql.Contains("discount_amount", StringComparison.Ordinal), "The child projection should select its component columns.");
Check(variantSql.Contains("product_id", StringComparison.Ordinal), "The child projection should join through product_id.");
Check(variantDetailsSql.Contains("discount_amount", StringComparison.Ordinal)
    && variantDetailsSql.Contains("product_id", StringComparison.Ordinal),
    "The child details projection should select its component columns and join through product_id.");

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
