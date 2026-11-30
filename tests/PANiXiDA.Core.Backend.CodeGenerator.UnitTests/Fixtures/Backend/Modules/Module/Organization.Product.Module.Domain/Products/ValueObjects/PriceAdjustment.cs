namespace Organization.Product.Module.Domain.Products.ValueObjects;

public readonly record struct PriceAdjustment(decimal Amount, string? Currency)
{
    public static Result<PriceAdjustment> Create(decimal amount, string? currency) =>
        Result.Success(new PriceAdjustment(amount, currency));
}
