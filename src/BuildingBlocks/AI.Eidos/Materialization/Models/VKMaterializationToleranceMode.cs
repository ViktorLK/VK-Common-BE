namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Defines tolerance level for deterministic local contract parsing and binding.
/// </summary>
public enum VKMaterializationToleranceMode : byte
{
    /// <summary>
    /// Strict mode (default). Any validation violation or deserialization failure aborts binding.
    /// </summary>
    Strict = 0,

    /// <summary>
    /// Lenient mode. Applies deterministic local JSON syntax repair (fence/BOM stripping, trailing comma removal) before binding.
    /// </summary>
    Lenient = 1
}
