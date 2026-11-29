namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record ReadComponent(string Name, StorageComponent Storage)
{
    public string SourceName => Storage.PropertyName;
    public string Type => Storage.ReadType;
    public string ResponseValue => Storage.GetReadValue(Name);
}
