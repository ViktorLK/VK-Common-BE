using System.Net.Http;

namespace VK.Blocks.Testing;

/// <summary>
/// Immutable snapshot of an outbound HTTP request captured by <see cref="VKRecordingHttpMessageHandler"/>.
/// </summary>
public sealed record VKRecordedHttpRequest
{
    /// <summary>
    /// Gets the HTTP method.
    /// </summary>
    public required HttpMethod Method { get; init; }

    /// <summary>
    /// Gets the target request URI.
    /// </summary>
    public required Uri RequestUri { get; init; }

    /// <summary>
    /// Gets the captured request headers.
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; init; }

    /// <summary>
    /// Gets the captured request content headers.
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> ContentHeaders { get; init; }

    /// <summary>
    /// Gets the UTF-8 string body of the request, if content was present.
    /// </summary>
    public string? Body { get; init; }

    /// <summary>
    /// Gets the timestamp when the request was recorded.
    /// </summary>
    public DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the first value of the specified header (case-insensitive) across request and content headers.
    /// </summary>
    /// <param name="name">The header name.</param>
    /// <returns>The first header value if present; otherwise <see langword="null"/>.</returns>
    public string? GetHeaderValue(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (Headers.TryGetValue(name, out var values) && values.Count > 0)
        {
            return values[0];
        }

        if (ContentHeaders.TryGetValue(name, out var contentValues) && contentValues.Count > 0)
        {
            return contentValues[0];
        }

        return null;
    }
}
