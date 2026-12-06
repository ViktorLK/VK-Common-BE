#pragma warning disable MEAI001

using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.ImageGeneration.Internal;

/// <summary>
/// Intercepts image generation calls to log execution duration without logging raw prompts.
/// Adheres to CS.06 (TimeProvider injected) and OR.01 ([LoggerMessage]).
/// </summary>
internal sealed class AuditImageGenerator(
    IImageGenerator innerGenerator,
    ILogger logger,
    TimeProvider? timeProvider = null)
    : DelegatingImageGenerator(VKGuard.NotNull(innerGenerator))
{
    private readonly ILogger _logger = VKGuard.NotNull(logger);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public override async Task<ImageGenerationResponse> GenerateAsync(
        ImageGenerationRequest request,
        ImageGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(request);
        var startTimestamp = _timeProvider.GetTimestamp();
        var traceId = Activity.Current?.TraceId.ToString();

        try
        {
            var response = await base.GenerateAsync(request, options, cancellationToken).ConfigureAwait(false);
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.ImageGenerationCompleted(durationMs, traceId);
            return response;
        }
        catch (Exception ex)
        {
            var durationMs = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _logger.ImageGenerationFailed(ex, durationMs, traceId);
            throw;
        }
    }
}
