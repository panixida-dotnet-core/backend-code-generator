namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record CommandComponent(string Name, string Type, string ParameterName)
{
    public bool Optional => Type.EndsWith('?');
}
