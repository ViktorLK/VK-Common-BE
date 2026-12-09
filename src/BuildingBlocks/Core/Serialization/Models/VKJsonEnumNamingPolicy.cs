namespace VK.Blocks.Core;

/// <summary>
/// Specifies the naming policy applied when serializing enum values as JSON strings.
/// </summary>
public enum VKJsonEnumNamingPolicy : byte
{
    /// <summary>
    /// Uses camelCase enum names (e.g., <c>"openAI"</c>, <c>"google"</c>).
    /// </summary>
    CamelCase = 0,

    /// <summary>
    /// Preserves PascalCase enum member names (e.g., <c>"OpenAI"</c>, <c>"Google"</c>).
    /// </summary>
    PascalCase = 1
}
