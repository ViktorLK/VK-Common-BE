using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Options for Eidos Schema Feature slice.
/// </summary>
[VKOptions]
public sealed partial record VKSchemaOptions : IVKBlockOptions
{
    public bool InjectSchemaHeader { get; init; } = false;
    public bool EnableSchemaCache { get; init; } = true;
    public string SchemaIdBaseUri { get; init; } = "https://vkblocks.io/schemas/";
    public int MaxCachedSchemas { get; init; } = 512;
    public int MaxRegisteredContracts { get; init; } = 512;
}
