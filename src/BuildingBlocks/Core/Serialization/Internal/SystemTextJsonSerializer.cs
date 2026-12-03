using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace VK.Blocks.Core.Serialization.Internal;

/// <summary>
/// A default implementation of <see cref="IVKJsonSerializer"/> using <see cref="System.Text.Json"/>.
/// </summary>
[SuppressMessage("VK.Determinism", "VK0004", Justification = "Default IVKJsonSerializer implementation wraps System.Text.Json.JsonSerializer.")] // [CS.06]
internal sealed class SystemTextJsonSerializer : IVKJsonSerializer
{
    private static readonly JsonSerializerOptions _defaultOptions = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    /// <inheritdoc />
    public string Serialize<T>(T value) => JsonSerializer.Serialize(value, _defaultOptions);

    /// <inheritdoc />
    public byte[] SerializeToUtf8Bytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, _defaultOptions);

    /// <inheritdoc />
    public T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, _defaultOptions);

    /// <inheritdoc />
    public object? Deserialize(string json, Type returnType) => JsonSerializer.Deserialize(json, returnType, _defaultOptions);

    /// <inheritdoc />
    public T? Deserialize<T>(ReadOnlySpan<byte> utf8Json) => JsonSerializer.Deserialize<T>(utf8Json, _defaultOptions);
}
