using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace VK.Blocks.Core;

/// <summary>
/// Provides the centralized <see cref="JsonSerializerOptions"/> defaults shared across VK.Blocks.
/// </summary>
public static class VKJsonSerializerDefaults
{
    /// <summary>
    /// Configures the specified <see cref="JsonSerializerOptions"/> with VK.Blocks standard settings.
    /// Calling this method multiple times on the same instance idempotently replaces any prior <see cref="JsonStringEnumConverter"/>.
    /// </summary>
    /// <param name="options">The <see cref="JsonSerializerOptions"/> instance to configure.</param>
    /// <param name="enumNamingPolicy">The casing policy applied when serializing enum values as strings.</param>
    /// <param name="allowIntegerEnumValues">Whether integer values are also accepted when deserializing enums.</param>
    public static void Configure(
        JsonSerializerOptions options,
        VKJsonEnumNamingPolicy enumNamingPolicy = VKJsonEnumNamingPolicy.CamelCase,
        bool allowIntegerEnumValues = true)
    {
        VKGuard.NotNull(options);
        VKGuard.EnumDefined(enumNamingPolicy);

        options.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.PropertyNameCaseInsensitive = true;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;

        for (var i = options.Converters.Count - 1; i >= 0; i--)
        {
            if (options.Converters[i] is JsonStringEnumConverter)
            {
                options.Converters.RemoveAt(i);
            }
        }

        JsonNamingPolicy? namingPolicy = enumNamingPolicy switch
        {
            VKJsonEnumNamingPolicy.CamelCase => JsonNamingPolicy.CamelCase,
            VKJsonEnumNamingPolicy.PascalCase => null,
            _ => JsonNamingPolicy.CamelCase
        };

        options.Converters.Add(new JsonStringEnumConverter(namingPolicy, allowIntegerEnumValues));
    }

    /// <summary>
    /// Creates a new <see cref="JsonSerializerOptions"/> configured with VK.Blocks standard settings.
    /// </summary>
    /// <param name="enumNamingPolicy">The casing policy applied when serializing enum values as strings.</param>
    /// <param name="allowIntegerEnumValues">Whether integer values are also accepted when deserializing enums.</param>
    /// <returns>A configured <see cref="JsonSerializerOptions"/> instance.</returns>
    public static JsonSerializerOptions CreateOptions(
        VKJsonEnumNamingPolicy enumNamingPolicy = VKJsonEnumNamingPolicy.CamelCase,
        bool allowIntegerEnumValues = true)
    {
        var options = new JsonSerializerOptions();
        Configure(options, enumNamingPolicy, allowIntegerEnumValues);
        return options;
    }
}
