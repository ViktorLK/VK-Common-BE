using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.MEAI.Embeddings.Internal;

/// <summary>
/// Adapts Microsoft.Extensions.AI IEmbeddingGenerator to VK.Blocks.AI IVKEmbeddingsEngine.
/// Adheres to ARCH-02 (Port-and-Adapter) and CS.01.
/// </summary>
internal sealed class DefaultEmbeddingsEngine(
    IEmbeddingGenerator<string, Embedding<float>> generator,
    IServiceProvider? serviceProvider = null,
    TimeProvider? timeProvider = null)
    : IVKEmbeddingsEngine
{
    private readonly IEmbeddingGenerator<string, Embedding<float>> _defaultGenerator = VKGuard.NotNull(generator);
    private readonly IServiceProvider? _serviceProvider = serviceProvider;
    private readonly TimeProvider _timeProvider = timeProvider ?? serviceProvider?.GetService<TimeProvider>() ?? TimeProvider.System;

    public async Task<VKResult<VKVector>> GenerateAsync(string text, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(text);

        using var scope = MEAIResilienceContextScope.Begin(
            VKResilienceContext.Create(
                operationKey: "ai:embeddings",
                traceId: Activity.Current?.TraceId.ToString(),
                operationName: "AIMEAI.Embeddings.GenerateAsync"));

        try
        {
            var generated = await _defaultGenerator.GenerateAsync([text], cancellationToken: cancellationToken).ConfigureAwait(false);
            if (generated is null || generated.Count == 0)
            {
                return VKResult.Failure<VKVector>(VKAIErrors.EmbeddingFailed);
            }

            var vector = generated[0].Vector;
            return VKResult.Success(new VKVector { Values = vector });
        }
        catch (Exception ex)
        {
            if (scope.RetryAfter is { } ra &&
                ra > TimeSpan.Zero &&
                !ex.Data.IsReadOnly &&
                !ex.Data.Contains(VKAIErrors.RetryAfterMsMetadataKey))
            {
                ex.Data[VKAIErrors.RetryAfterMsMetadataKey] = ra.TotalMilliseconds;
            }

            return AIMEAIErrorMapper.MapToResult<VKVector>(
                ex,
                _timeProvider,
                _serviceProvider?.GetServices<IVKMEAIProviderAdapter>());
        }
    }
}
