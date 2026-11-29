using PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed class CommandComponentNamesTests
{
    [Fact(DisplayName = "Use short component names and resolve collisions with fields, IDs, and other components")]
    public void NamesCommandComponents()
    {
        ValueComponent[] price =
        [
            new("Amount", "decimal", "amount"),
            new("Currency", "string", "currency"),
            new("Id", "Guid", "id")
        ];
        ValueComponent[] listPrice =
        [
            new("Amount", "decimal", "amount"),
            new("Currency", "string", "currency"),
            new("Provider", "string?", "provider")
        ];
        CodeField[] fields =
        [
            new("PriceAmount", "decimal", false, null, null, false),
            new("Price", "", false, "Money", null, false, price),
            new("ListPrice", "", true, "Money", null, false, listPrice) { NullableFactoryComponents = listPrice }
        ];

        var bound = FieldComponentNames.BindCommands(fields, ["Id"]);

        bound[0].ShouldBe(fields[0]);
        bound[1].CommandComponents.ShouldBe(
        [
            new("PriceAmount2", "decimal", "amount"),
            new("PriceCurrency", "string", "currency"),
            new("PriceId", "Guid", "id")
        ]);
        bound[2].CommandComponents.ShouldBe(
        [
            new("ListPriceAmount", "decimal?", "amount"),
            new("ListPriceCurrency", "string?", "currency"),
            new("Provider", "string?", "provider")
        ]);
    }
}
