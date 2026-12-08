using System;
using System.Collections.Concurrent;

namespace VK.Blocks.AI.MEAI.Common.DependencyInjection.Internal;

/// <summary>
/// Deduplicates Singleton AI client pipelines by canonical <see cref="VKAIMEAIOptions.ProviderSettings"/> key
/// so default and keyed DI lookups (<c>null</c>, enum, or string keys) share a single pipeline instance.
/// </summary>
internal sealed class MEAIClientRegistry<TClient> : IDisposable
    where TClient : class
{
    private readonly ConcurrentDictionary<string, Lazy<TClient>> _clients = new(StringComparer.OrdinalIgnoreCase);

    public TClient GetOrAdd(string canonicalKey, Func<TClient> factory)
    {
        var lazy = _clients.GetOrAdd(canonicalKey, _ => new Lazy<TClient>(factory));
        return lazy.Value;
    }

    public void Dispose()
    {
        foreach (var lazy in _clients.Values)
        {
            if (lazy.IsValueCreated && lazy.Value is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        _clients.Clear();
    }
}
