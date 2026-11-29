using Organization.Product.Module.Domain.Products.ValueObjects;

namespace Organization.Product.Module.Domain.Products.Entities.ProductVariants;

public sealed class ProductVariant : Entity<ProductVariantId>
{
    private ProductVariant(ProductVariantId id, ProductId productId, ProductSku sku, InventoryStock stock)
        : base(id)
    {
        ProductId = productId;
        Sku = sku;
        Stock = stock;
        Price = null!;
    }

    private ProductVariant(ProductVariantId id, ProductId productId, ProductSku sku, Money price, InventoryStock stock)
        : this(id, productId, sku, stock)
    {
        Price = price;
    }

    public ProductId ProductId { get; private set; }
    public ProductSku Sku { get; private set; }
    public Money Price { get; private set; }
    public PriceAdjustment? Discount { get; private set; }
    public InventoryStock Stock { get; private set; }

    internal static Result<ProductVariant> Create(ProductId productId, ProductSku sku, Money price, InventoryStock stock) =>
        Result.Success(new ProductVariant(id: ProductVariantId.New(), productId: productId, sku: sku, price: price, stock: stock));

    internal Result Update(ProductSku sku, Money price, InventoryStock stock)
    {
        Sku = sku;
        Price = price;
        Stock = stock;
        return Result.Success();
    }
}
