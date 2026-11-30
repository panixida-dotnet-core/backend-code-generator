using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using Organization.Product.Module.Domain.Products.Entities.ProductVariants;
using Organization.Product.Module.Infrastructure.Persistence.Core;
using Organization.Product.Module.Infrastructure.Persistence.Features.Products.Read.DbModels;

const string connection = "Host=localhost;Database=code_generator_fixture";
using var write = new ModuleWriteDbContext(new DbContextOptionsBuilder<ModuleWriteDbContext>()
    .UseNpgsql(connection)
    .UseSnakeCaseNamingConvention()
    .Options, []);
using var read = new ModuleReadDbContext(new DbContextOptionsBuilder<ModuleReadDbContext>()
    .UseNpgsql(connection)
    .UseSnakeCaseNamingConvention()
    .Options);

var writeEntity = write.Model.FindEntityType(typeof(ProductVariant))!;
var readEntity = read.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(ProductVariantReadDbModel))!;
var writeTable = StoreObjectIdentifier.Create(writeEntity, StoreObjectType.Table)!.Value;
var readTable = StoreObjectIdentifier.Create(readEntity, StoreObjectType.Table)!.Value;
var relationship = readEntity.GetForeignKeys().Single();
var sql = read.Set<ProductReadDbModel>().SelectMany(product => product.Variants).ToQueryString();

if (write.Model.FindEntityType(typeof(ProductVariantReadDbModel)) is not null
    || writeTable != readTable
    || !readEntity.IsTableExcludedFromMigrations()
    || readEntity.FindPrimaryKey()!.Properties.Single().Name != nameof(ProductVariantReadDbModel.Id)
    || relationship.IsOwnership
    || relationship.DependentToPrincipal?.Name != nameof(ProductVariantReadDbModel.ParentProduct1)
    || relationship.Properties.Single().PropertyInfo?.Name != nameof(ProductVariantReadDbModel.OwnerId)
    || !sql.Contains("INNER JOIN product_variants", StringComparison.Ordinal)
    || !sql.Contains(".owner_id", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"The child read model must share the write table and preserve the CLR foreign key. {sql}");
}
