using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige.Redaction.Internal;

/// <summary>
/// Startup guard that fails host boot if payload capture is enabled without a registered <see cref="IVKAIAuditRedactor"/> ([BASE-03]).
/// </summary>
internal sealed class VestigeRedactionStartupValidator(
    VKAICaptureOptions captureOptions,
    VKAILevelsOptions levelsOptions,
    IVKAIAuditRedactor? redactor = null) : IHostedService
{
    private readonly VKAICaptureOptions _captureOptions = VKGuard.NotNull(captureOptions);
    private readonly VKAILevelsOptions _levelsOptions = VKGuard.NotNull(levelsOptions);
    private readonly IVKAIAuditRedactor? _redactor = redactor;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_captureOptions.Enabled || !_levelsOptions.Enabled)
        {
            return Task.CompletedTask;
        }

        bool payloadCapturePossible =
            _levelsOptions.DefaultLevel != VKAIAuditCaptureLevel.Metadata ||
            (_levelsOptions.UpgradeOnError && _levelsOptions.ErrorUpgradeLevel != VKAIAuditCaptureLevel.Metadata) ||
            _levelsOptions.TenantOverrides.Values.Any(v => v != VKAIAuditCaptureLevel.Metadata);

        if (payloadCapturePossible && _redactor is null)
        {
            throw new InvalidOperationException(
                "AI.Vestige payload capture is enabled (via DefaultLevel, ErrorUpgradeLevel, or TenantOverrides), " +
                "but no IVKAIAuditRedactor is registered. Register AddRedaction() or OverrideAuditRedactor<T>() before startup.");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
