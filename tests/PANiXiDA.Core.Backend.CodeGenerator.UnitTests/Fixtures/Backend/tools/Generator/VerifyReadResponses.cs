using Organization.Product.Module.Application.Products.Read.GetDetails;
using Organization.Product.Module.Application.Products.Read.GetList;
using Organization.Product.Module.Presentation.Features.Products.Read.GetDetails;
using Organization.Product.Module.Presentation.Features.ProductVariants.Read.GetDetails;
using Organization.Product.Module.Presentation.Features.ProductVariants.Read.GetList;

var product = new ProductDetailsReadModel(Guid.NewGuid(), "Product", "Physical", null, 35m, "USD");
var response = ProductDetailsMapper.ToResponse(product);
if (response.ListPrice is not { Amount: 35m, Currency: "USD" }
    || ProductDetailsMapper.ToResponse(product with { Amount = null, Currency = null }).ListPrice is not null)
{
    throw new InvalidOperationException("Product details must preserve the HTTP price shape.");
}

var variant = new ProductVariantDetailsReadModel(Guid.NewGuid(), "sku", 20m, "USD", 5m, null, 1);
var variantResponse = ProductVariantDetailsMapper.ToResponse(variant);
if (variantResponse.Price is not { Amount: 20m, Currency: "USD" }
    || variantResponse.Discount is not { Amount: 5m, Currency: null })
{
    throw new InvalidOperationException("Variant details must preserve both HTTP value objects.");
}

var item = new ProductVariantListItemReadModel(variant.Id, "sku", 20m, "USD", null, null, 1);
var page = PaginationResult<ProductVariantListItemReadModel>.Create([item], 1, 10, 1);
var itemResponse = GetProductVariantsListMapper.ToResponse(page).Items.Single();
if (itemResponse.Price is not { Amount: 20m, Currency: "USD" } || itemResponse.Discount is not null)
{
    throw new InvalidOperationException("Variant list items must preserve price and absent discount.");
}
