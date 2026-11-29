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
using var read = new CustomReadDbContext(new DbContextOptionsBuilder<CustomReadDbContext>()
    .UseNpgsql(connection)
    .UseSnakeCaseNamingConvention()
    .Options);

var writeEntity = write.Model.FindEntityType(typeof(ProductVariant))!;
var readEntity = read.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(CatalogVariantReadDbModel))!;
var writeTable = StoreObjectIdentifier.Create(writeEntity, StoreObjectType.Table)!.Value;
var readTable = StoreObjectIdentifier.Create(readEntity, StoreObjectType.Table)!.Value;
var relationship = readEntity.GetForeignKeys().Single();
var sql = read.Set<ProductReadDbModel>().SelectMany(product => product.Variants).ToQueryString();

if (write.Model.FindEntityType(typeof(CatalogVariantReadDbModel)) is not null
    || writeTable != readTable
    || !readEntity.IsTableExcludedFromMigrations()
    || readEntity.FindPrimaryKey()!.Properties.Single().Name != nameof(CatalogVariantReadDbModel.Id)
    || relationship.IsOwnership
    || relationship.DependentToPrincipal?.Name != nameof(CatalogVariantReadDbModel.ParentProduct1)
    || relationship.Properties.Single().PropertyInfo?.Name != nameof(CatalogVariantReadDbModel.OwnerId)
    || !sql.Contains("INNER JOIN product_variants", StringComparison.Ordinal)
    || !sql.Contains(".owner_id", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"The renamed read model must preserve the write table and CLR foreign key. {sql}");
}

file sealed class CustomReadDbContext(DbContextOptions<CustomReadDbContext> options)
    : ReadDbContext<CustomReadDbContext>(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        CatalogVariantReadDbModelConfiguration.Configure(modelBuilder);
    }
}
