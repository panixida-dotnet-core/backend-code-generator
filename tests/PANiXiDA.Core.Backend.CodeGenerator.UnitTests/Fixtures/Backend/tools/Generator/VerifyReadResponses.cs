using System.Text.Json;

using Organization.Product.Module.Application.Products.Read.GetDetails;
using Organization.Product.Module.Application.Products.Read.GetList;
using Organization.Product.Module.Presentation.Features.Products.Read.GetDetails;
using Organization.Product.Module.Presentation.Features.Products.Read.GetList;
using Organization.Product.Module.Presentation.Features.ProductVariants.Read.GetDetails;
using Organization.Product.Module.Presentation.Features.ProductVariants.Read.GetList;

var product = new ProductDetailsReadModel(Guid.NewGuid(), "Product", "Physical", null, 35m, "USD");
var response = ProductDetailsMapper.ToResponse(product);
if (response is not { Amount: 35m, Currency: "USD" }
    || ProductDetailsMapper.ToResponse(product with { Amount = null, Currency = null })
        is not { Amount: null, Currency: null })
{
    throw new InvalidOperationException("Product details must preserve flat and nullable price components.");
}

var productItem = new ProductListItemReadModel(product.Id, "Product", "Physical", 35m, "USD");
var products = PaginationResult<ProductListItemReadModel>.Create([productItem], 1, 10, 1);
var productItemResponse = GetProductsListMapper.ToResponse(products).Items.Single();
if (productItemResponse is not { Amount: 35m, Currency: "USD" })
{
    throw new InvalidOperationException("Product list items must include flat price components.");
}

var variant = new ProductVariantDetailsReadModel(Guid.NewGuid(), "sku", 20m, "USD", 5m, null, 1);
var variantResponse = ProductVariantDetailsMapper.ToResponse(variant);
if (variantResponse is not { PriceAmount: 20m, PriceCurrency: "USD", DiscountAmount: 5m, DiscountCurrency: null })
{
    throw new InvalidOperationException("Variant details must preserve distinct price and discount fields.");
}

var item = new ProductVariantListItemReadModel(variant.Id, "sku", 20m, "USD", null, null, 1);
var page = PaginationResult<ProductVariantListItemReadModel>.Create([item], 1, 10, 1);
var itemResponse = GetProductVariantsListMapper.ToResponse(page).Items.Single();
if (itemResponse is not { PriceAmount: 20m, PriceCurrency: "USD", DiscountAmount: null, DiscountCurrency: null })
{
    throw new InvalidOperationException("Variant list items must preserve flat price and nullable discount fields.");
}

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var productJson = JsonSerializer.SerializeToElement(response, jsonOptions);
var variantJson = JsonSerializer.SerializeToElement(variantResponse, jsonOptions);
if (productJson.GetProperty("amount").GetDecimal() != 35m
    || productJson.TryGetProperty("listPrice", out _)
    || variantJson.GetProperty("priceAmount").GetDecimal() != 20m
    || variantJson.GetProperty("discountAmount").GetDecimal() != 5m
    || variantJson.TryGetProperty("price", out _)
    || variantJson.TryGetProperty("discount", out _))
{
    throw new InvalidOperationException("HTTP JSON must expose compound components as top-level fields.");
}
