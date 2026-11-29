namespace PANiXiDA.Core.Backend.CodeGenerator.Generation.Models;

internal sealed record CodeField(
    string Name,
    string Type,
    bool Optional,
    string? ValueObject,
    string? ValueMember,
    bool HasMaxLength,
    IReadOnlyList<ValueComponent>? Components = null,
    bool NullableStruct = false)
{
    public bool Composite => Components is not null;
    public bool PrimitiveCollection { get; init; }

    public string? ParameterName { get; init; }
    public bool BindsDomainValue { get; init; }

    public IReadOnlyList<ValueComponent>? NullableFactoryComponents { get; init; }
    public IReadOnlyList<CommandComponent>? CommandComponents { get; init; }
    public IReadOnlyList<ReadComponent> ReadComponents { get; init; } = [];

    public string LocalName => char.ToLowerInvariant(Name[0]) + Name[1..];

    public string DomainArgument => BindsDomainValue ? $"{LocalName}Result.Value" : $"command.{Name}";

    public bool RequiredString => Type == "string";

    public bool HasValidation => !Composite && (RequiredString || ValueObject is not null);

    public StorageComponent[] StorageComponents =>
        [.. Components!.Select(component => new StorageComponent(component, Name, Optional))];

    public ReadComponent RequiredReadComponent => ReadComponents.First(component => !component.Storage.Optional);
}
