using PANiXiDA.Core.Backend.CodeGenerator.Generation.Domain;

namespace PANiXiDA.Core.Backend.CodeGenerator.Templating;

internal sealed record TestArtifact(string Subject, string ProjectSuffix, string Template)
{
    internal static TestArtifact? For(TemplateArtifact artifact) => artifact.Layer switch
    {
        ModuleLayer.Application when artifact.Name.EndsWith("Handler", StringComparison.Ordinal)
            => new(artifact.Name, "UnitTests", "Handler"),
        ModuleLayer.Application when artifact.Name.EndsWith("Validator", StringComparison.Ordinal)
            => new(artifact.Name, "UnitTests", "Validator"),
        ModuleLayer.Infrastructure when artifact.Name is "Repository" or "ReadRepository"
            => new(artifact.Name, "IntegrationTests", "Repository"),
        ModuleLayer.Presentation when artifact.Name.EndsWith("Endpoint", StringComparison.Ordinal)
            => new(artifact.Name, "FunctionalTests", "Endpoint"),
        _ => null
    };
}
