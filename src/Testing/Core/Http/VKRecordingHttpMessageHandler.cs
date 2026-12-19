using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using VK.Blocks.Core;

namespace VK.Blocks.Testing;

/// <summary>
/// In-process <see cref="HttpMessageHandler"/> that records all outbound HTTP requests and dispatches
/// deterministic responses based on registered route predicates.
/// </summary>
public sealed class VKRecordingHttpMessageHandler : HttpMessageHandler
{
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentQueue<VKRecordedHttpRequest> _requests = new();
    private readonly List<RouteEntry> _routes = [];
    private Func<VKRecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>>? _fallback;

    /// <summary>
    /// Initializes a new instance of the <see cref="VKRecordingHttpMessageHandler"/> class.
    /// </summary>
    /// <param name="timeProvider">Optional time provider for request timestamps.</param>
    public VKRecordingHttpMessageHandler(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? new VKFakeTimeProvider();
    }

    /// <summary>
    /// Gets all recorded requests in chronological order.
    /// </summary>
    public IReadOnlyList<VKRecordedHttpRequest> Requests => _requests.ToArray();

    /// <summary>
    /// Clears all recorded requests.
    /// </summary>
    public void Clear() => _requests.Clear();

    /// <summary>
    /// Registers a route handler matching <paramref name="predicate"/>.
    /// </summary>
    public VKRecordingHttpMessageHandler On(
        Func<VKRecordedHttpRequest, bool> predicate,
        Func<VKRecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        VKGuard.NotNull(predicate);
        VKGuard.NotNull(responder);
        _routes.Add(new RouteEntry(predicate, responder));
        return this;
    }

    /// <summary>
    /// Registers an asynchronous route handler when the request URI contains <paramref name="pathFragment"/>.
    /// </summary>
    public VKRecordingHttpMessageHandler OnPathContains(
        string pathFragment,
        Func<VKRecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        VKGuard.NotNullOrWhiteSpace(pathFragment);
        VKGuard.NotNull(responder);
        return On(
            req => req.RequestUri.OriginalString.Contains(pathFragment, StringComparison.OrdinalIgnoreCase),
            responder);
    }

    /// <summary>
    /// Registers a synchronous route handler when the request URI contains <paramref name="pathFragment"/>.
    /// </summary>
    public VKRecordingHttpMessageHandler OnPathContains(
        string pathFragment,
        Func<VKRecordedHttpRequest, HttpResponseMessage> responder)
    {
        VKGuard.NotNullOrWhiteSpace(pathFragment);
        VKGuard.NotNull(responder);
        return OnPathContains(pathFragment, (req, _) => Task.FromResult(responder(req)));
    }

    /// <summary>
    /// Registers a fallback responder when no explicit route matches.
    /// </summary>
    public VKRecordingHttpMessageHandler WithFallback(
        Func<VKRecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        _fallback = VKGuard.NotNull(responder);
        return this;
    }

    /// <summary>
    /// Creates an <see cref="HttpResponseMessage"/> with JSON content and optional headers.
    /// </summary>
    public static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        if (headers is not null)
        {
            foreach (var (key, value) in headers)
            {
                if (!response.Headers.TryAddWithoutValidation(key, value))
                {
                    response.Content.Headers.TryAddWithoutValidation(key, value);
                }
            }
        }

        return response;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        VKGuard.NotNull(request);

        string? body = null;
        if (request.Content is not null)
        {
            body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        var recorded = new VKRecordedHttpRequest
        {
            Method = request.Method,
            RequestUri = request.RequestUri ?? new Uri("about:blank"),
            Headers = CopyHeaders(request.Headers),
            ContentHeaders = request.Content is not null
                ? CopyHeaders(request.Content.Headers)
                : new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase),
            Body = body,
            RecordedAt = _timeProvider.GetUtcNow()
        };

        _requests.Enqueue(recorded);

        foreach (RouteEntry route in _routes)
        {
            if (route.Predicate(recorded))
            {
                return await route.Responder(recorded, cancellationToken).ConfigureAwait(false);
            }
        }

        if (_fallback is not null)
        {
            return await _fallback(recorded, cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"Unexpected outbound HTTP request '{recorded.Method} {recorded.RequestUri}' was not matched by any registered test route.");
    }

    private static Dictionary<string, IReadOnlyList<string>> CopyHeaders(HttpHeaders headers)
    {
        var dict = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in headers)
        {
            dict[header.Key] = [.. header.Value];
        }

        return dict;
    }

    private sealed record RouteEntry(
        Func<VKRecordedHttpRequest, bool> Predicate,
        Func<VKRecordedHttpRequest, CancellationToken, Task<HttpResponseMessage>> Responder);
}
