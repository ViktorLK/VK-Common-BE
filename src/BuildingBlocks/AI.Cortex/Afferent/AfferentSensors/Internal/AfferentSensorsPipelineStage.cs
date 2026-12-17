using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Cortex.AfferentSensors.Diagnostics.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentSensors.Internal;

internal sealed class AfferentSensorsPipelineStage : IVKPsychePipelineStage
{
    private readonly IVKSystemEventDispatcher _eventDispatcher;
    private readonly VKAfferentSensorsOptions _options;
    private readonly ILogger<AfferentSensorsPipelineStage> _logger;

    public bool IsActive => _options.Enabled;

    public VKPipelineSchedule Schedule => new(250, false, null, VKPipelinePhase.Before);

    public AfferentSensorsPipelineStage(
        IVKSystemEventDispatcher eventDispatcher,
        VKAfferentSensorsOptions options,
        ILogger<AfferentSensorsPipelineStage> logger)
    {
        _eventDispatcher = VKGuard.NotNull(eventDispatcher);
        _options = VKGuard.NotNull(options);
        _logger = VKGuard.NotNull(logger);
    }

    public async Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(context);

        var result = await _eventDispatcher.ConsumeEventsAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            AfferentSensorsDiagnostics.EventConsumptionFailed(_logger, result.FirstError.Code);
            return VKResult.Success();
        }

        if (result.Value.Count > 0)
        {
            context.SetState<IReadOnlyList<VKSystemEvent>>(result.Value);
        }

        return VKResult.Success();
    }
}
