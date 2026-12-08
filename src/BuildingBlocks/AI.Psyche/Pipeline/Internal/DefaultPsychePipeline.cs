using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.Pipeline.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Psyche.Pipeline.Internal;

/// <summary>
/// Default implementation of <see cref="IVKPsychePipeline"/>.
/// </summary>
internal sealed class DefaultPsychePipeline : IVKPsychePipeline
{
    private readonly IVKPsychePipelineExecutor _executor;
    private readonly IVKGuidGenerator _guidGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultPsychePipeline> _logger;
    private readonly IServiceProvider _services;

    public DefaultPsychePipeline(
        IVKPsychePipelineExecutor executor,
        IVKGuidGenerator guidGenerator,
        TimeProvider timeProvider,
        ILogger<DefaultPsychePipeline> logger,
        IServiceProvider services)
    {
        _executor = VKGuard.NotNull(executor);
        _guidGenerator = VKGuard.NotNull(guidGenerator);
        _timeProvider = VKGuard.NotNull(timeProvider);
        _logger = VKGuard.NotNull(logger);
        _services = VKGuard.NotNull(services);
    }

    public async Task<VKResult<VKPsycheResponse>> ExecuteAsync(
        VKPsycheRequest request,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);

        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = request.CorrelationId ?? _guidGenerator.Create().ToString();
        var now = _timeProvider.GetUtcNow();

        _logger.PipelineStarted(
            request.PersonaId,
            request.SessionId,
            traceId);

        var context = new VKPsycheContext
        {
            Request = request,
            CorrelationId = traceId,
            CreatedAt = request.CreatedAt ?? now,
            Services = _services
        };

        var result = await _executor.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);

        var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

        if (result.IsFailure)
        {
            _logger.PipelineFailed(
                traceId,
                result.FirstError.Code,
                result.FirstError.Description);

            return result;
        }

        _logger.PipelineCompleted(traceId, elapsedMs);

        return result;
    }

    public async IAsyncEnumerable<VKResult<VKPsycheStreamingChunk>> ExecuteStreamingAsync(
        VKPsycheRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);

        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = request.CorrelationId ?? _guidGenerator.Create().ToString();
        var now = _timeProvider.GetUtcNow();

        _logger.PipelineStarted(
            request.PersonaId,
            request.SessionId,
            traceId);

        var context = new VKPsycheContext
        {
            Request = request,
            CorrelationId = traceId,
            CreatedAt = request.CreatedAt ?? now,
            Services = _services
        };

        bool failed = false;
        await foreach (var chunk in _executor.ExecuteStreamingAsync(context, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (chunk.IsFailure)
            {
                failed = true;
                _logger.PipelineFailed(
                    traceId,
                    chunk.FirstError.Code,
                    chunk.FirstError.Description);
            }

            yield return chunk;
        }

        if (!failed)
        {
            var elapsedMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.PipelineCompleted(traceId, elapsedMs);
        }
    }
}
