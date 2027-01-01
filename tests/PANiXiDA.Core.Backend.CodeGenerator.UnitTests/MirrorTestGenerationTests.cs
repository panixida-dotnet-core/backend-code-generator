namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed class MirrorTestGenerationTests
{
    [Fact(DisplayName = "Mirror each test into the layer and feature of its production artifact")]
    public async Task GenerateAsync_Should_MirrorTests_When_ProducingAggregateAndChildArtifacts()
    {
        using var backend = new ScratchBackend();
        const string module = ScratchBackend.ModuleName;
        const string testRoot = "tests/Modules/Module";
        foreach (var kind in new[] { "UnitTests", "IntegrationTests", "FunctionalTests" })
        {
            backend.Write($"{testRoot}/{module}.{kind}/{module}.{kind}.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        }

        var files = await backend.RunAsync(ScratchBackend.Job(
            "CreateCommand", "CreateHandler", "CreateHandlerTests",
            "GetDetailsQueryValidator", "GetDetailsQueryValidatorTests",
            "ChildGetDetailsHandler", "ChildGetDetailsHandlerTests",
            "ChildReadRepository", "ChildReadRepositoryTests",
            "ChildCreateEndpoint", "ChildCreateEndpointTests"));

        var mirrors = files.Where(file => file.Path.EndsWith("Tests.cs", StringComparison.Ordinal)).ToArray();
        mirrors.Select(file => file.Path.Replace('\\', '/')).ShouldBe(
            [
                $"{testRoot}/{module}.UnitTests/Application/Products/Write/Create/CreateProductHandlerTests.cs",
                $"{testRoot}/{module}.UnitTests/Application/Products/Read/GetDetails/GetProductDetailsQueryValidatorTests.cs",
                $"{testRoot}/{module}.UnitTests/Application/Products/Read/GetDetails/GetProductVariantDetailsHandlerTests.cs",
                $"{testRoot}/{module}.IntegrationTests/Infrastructure/Persistence/Features/Products/Read/ProductVariantsReadRepositoryTests.cs",
                $"{testRoot}/{module}.FunctionalTests/Presentation/Features/ProductVariants/Write/Create/CreateProductVariantEndpointTests.cs"
            ], ignoreOrder: true);
        backend.Read(mirrors.Single(file => file.Path.EndsWith("ProductVariantsReadRepositoryTests.cs", StringComparison.Ordinal)).Path)
            .ShouldContain($"namespace {module}.IntegrationTests.Infrastructure.Persistence.Features.Products.Read;");
    }

    [Fact(DisplayName = "Reject a mirror whose production artifact has not been generated")]
    public async Task GenerateAsync_Should_RejectMirror_When_ProductionArtifactIsMissing()
    {
        using var backend = new ScratchBackend();
        const string project = ScratchBackend.ModuleName + ".UnitTests";
        backend.Write($"tests/Modules/Module/{project}/{project}.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => backend.RunAsync(ScratchBackend.Job("CreateHandlerTests")));

        exception.Message.ShouldContain("'CreateHandlerTests' requires 'CreateHandler'");
    }

    [Fact(DisplayName = "GenerateAsync should mirror the validator when its production file already exists")]
    public async Task GenerateAsync_Should_MirrorValidator_When_ProductionFileAlreadyExists()
    {
        using var backend = new ScratchBackend();
        const string project = ScratchBackend.ModuleName + ".UnitTests";
        backend.Write($"tests/Modules/Module/{project}/{project}.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        await backend.RunAsync(ScratchBackend.Job("Filter", "FilterValidator"));

        var file = (await backend.RunAsync(ScratchBackend.Job("FilterValidatorTests"))).Single();

        file.Path.Replace('\\', '/').ShouldBe(
            $"tests/Modules/Module/{project}/Application/Products/Common/Filters/ProductsFilterValidatorTests.cs");
        backend.Read(file.Path).ShouldContain("var validator = new ProductsFilterValidator();");
    }
}
