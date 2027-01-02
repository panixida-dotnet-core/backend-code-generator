namespace PANiXiDA.Core.Backend.CodeGenerator.UnitTests;

public sealed class MirrorTestGenerationTests
{
    [Theory(DisplayName = "Mirror each test into the layer and feature of its production artifact")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GenerateAsync_Should_MirrorTests_When_ProducingAggregateAndChildArtifacts(bool underSourceDirectory)
    {
        using var backend = new ScratchBackend();
        const string module = ScratchBackend.ModuleName;
        const string testRoot = "tests/Modules/Module";
        foreach (var kind in new[] { "UnitTests", "IntegrationTests", "FunctionalTests" })
        {
            backend.Write($"{testRoot}/{module}.{kind}/{module}.{kind}.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        }

        var job = ScratchBackend.Job(
            "CreateCommand", "CreateHandler", "CreateHandlerTests",
            "GetDetailsQueryValidator", "GetDetailsQueryValidatorTests",
            "ChildGetDetailsHandler", "ChildGetDetailsHandlerTests",
            "ChildDetailsReadModel", "ChildListItemReadModel", "ChildReadRepository", "ChildReadRepositoryTests",
            "ChildCreateEndpoint", "ChildCreateEndpointTests");
        if (underSourceDirectory)
        {
            Directory.CreateDirectory(backend.FullPath("src"));
            Directory.Move(backend.FullPath("Modules"), backend.FullPath("src/Modules"));
            job["pathToModels"] = $"src/{ScratchBackend.DomainDirectory}";
        }

        var files = await backend.RunAsync(job);

        var mirrors = files.Where(file => file.Path.EndsWith("Tests.cs", StringComparison.Ordinal)).ToArray();
        mirrors.Select(file => file.Path.Replace('\\', '/')).ShouldBe(
            [
                $"{testRoot}/{module}.UnitTests/Application/Products/Write/Create/CreateProductHandlerTests.cs",
                $"{testRoot}/{module}.UnitTests/Application/Products/Read/GetDetails/GetProductDetailsQueryValidatorTests.cs",
                $"{testRoot}/{module}.UnitTests/Application/Products/Read/GetDetails/GetProductVariantDetailsHandlerTests.cs",
                $"{testRoot}/{module}.IntegrationTests/Infrastructure/Persistence/Features/Products/Read/ProductVariantsReadRepositoryTests.cs",
                $"{testRoot}/{module}.FunctionalTests/Presentation/Features/ProductVariants/Write/Create/CreateProductVariantEndpointTests.cs"
            ], ignoreOrder: true);
        var repository = backend.Read(
            mirrors.Single(file => file.Path.EndsWith("ProductVariantsReadRepositoryTests.cs", StringComparison.Ordinal)).Path);
        repository.ShouldContain($"namespace {module}.IntegrationTests.Infrastructure.Persistence.Features.Products.Read;");
        repository.ShouldContain("AnyAsync_Should_");
        repository.ShouldContain("ExistsByIdAsync_Should_");
        repository.ShouldContain("GetByIdAsync_Should_");
        repository.ShouldContain("GetPagedListAsync_Should_");
    }

    [Theory(DisplayName = "Reject a mirror whose production artifact has not been generated")]
    [InlineData("CreateHandler")]
    [InlineData("ChildCreateHandler")]
    public async Task GenerateAsync_Should_RejectMirror_When_ProductionArtifactIsMissing(string subject)
    {
        using var backend = new ScratchBackend();
        const string project = ScratchBackend.ModuleName + ".UnitTests";
        backend.Write($"tests/Modules/Module/{project}/{project}.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => backend.RunAsync(ScratchBackend.Job(subject + "Tests")));

        exception.Message.ShouldContain($"'{subject}Tests' requires '{subject}'");
    }

    [Fact(DisplayName = "Report the missing test project before writing any files")]
    public async Task GenerateAsync_Should_RejectMirror_When_TestProjectIsMissing()
    {
        using var backend = new ScratchBackend();
        var job = ScratchBackend.Job("CreateHandler", "CreateHandlerTests");

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => backend.RunAsync(job));

        exception.Message.ShouldContain($"Test project '{ScratchBackend.ModuleName}.UnitTests' was not found");
        Directory.EnumerateFiles(backend.Root, "CreateProductHandler.cs", SearchOption.AllDirectories).ShouldBeEmpty();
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
