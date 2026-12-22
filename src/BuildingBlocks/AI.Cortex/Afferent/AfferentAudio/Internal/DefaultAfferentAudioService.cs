using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.AI.Cortex.AfferentAudio.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentAudio.Internal;

internal sealed class DefaultAfferentAudioService : IVKAfferentAudioService
{
    private readonly IVKTranscriptionEngine _transcriptionEngine;
    private readonly VKAfferentAudioOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DefaultAfferentAudioService> _logger;

    public DefaultAfferentAudioService(
        IVKTranscriptionEngine transcriptionEngine,
        VKAfferentAudioOptions? options = null,
        TimeProvider? timeProvider = null,
        ILogger<DefaultAfferentAudioService>? logger = null)
    {
        _transcriptionEngine = VKGuard.NotNull(transcriptionEngine);
        _options = options ?? new VKAfferentAudioOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<DefaultAfferentAudioService>.Instance;
    }

    public async Task<VKResult<string>> TranscribeAsync(Stream audioStream, CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioStream);

        var detailed = await TranscribeDetailedAsync(
            new VKAfferentAudioInput { AudioStream = audioStream },
            cancellationToken).ConfigureAwait(false);

        return detailed.IsFailure
            ? VKResult.Failure<string>(detailed.Errors)
            : VKResult.Success(detailed.Value.Text);
    }

    public async Task<VKResult<VKAfferentAudioTranscript>> TranscribeDetailedAsync(
        VKAfferentAudioInput input,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(input);
        VKGuard.NotNull(input.AudioStream);
        cancellationToken.ThrowIfCancellationRequested();

        var validation = ValidateInput(input);
        if (validation.IsFailure)
        {
            AfferentAudioDiagnostics.TranscriptionFailed(_logger, validation.FirstError.Code);
            return VKResult.Failure<VKAfferentAudioTranscript>(validation.Errors);
        }

        var merged = input.Args.Merge(_options);
        var transcriptionArgs = new VKTranscriptionArgs
        {
            Provider = merged.Provider,
            ModelId = merged.ModelId,
            Language = string.IsNullOrWhiteSpace(merged.DefaultLanguage) ? null : merged.DefaultLanguage,
            Translate = merged.Translate,
            EnableTimestamps = merged.EnableTimestamps,
            EnableDiarization = merged.EnableDiarization,
            ResponseFormat = (merged.EnableTimestamps || merged.EnableDiarization) ? "verbose_json" : null,
            Temperature = merged.Temperature
        };

        var startTs = _timeProvider.GetTimestamp();
        VKAfferentAudioTranscript transcript;

        if (merged.EnableTimestamps || merged.EnableDiarization)
        {
            var detailedResult = await _transcriptionEngine
                .TranscribeDetailedAsync(input.AudioStream, transcriptionArgs, cancellationToken)
                .ConfigureAwait(false);

            if (detailedResult.IsFailure)
            {
                AfferentAudioDiagnostics.TranscriptionFailed(_logger, detailedResult.FirstError.Code);
                return VKResult.Failure<VKAfferentAudioTranscript>(detailedResult.Errors);
            }

            var rawText = detailedResult.Value.Text ?? string.Empty;
            var normalizedText = merged.TrimWhitespace ? rawText.Trim() : rawText;

            transcript = new VKAfferentAudioTranscript
            {
                Text = normalizedText,
                Language = detailedResult.Value.Language ?? transcriptionArgs.Language,
                Segments = detailedResult.Value.Segments,
                Duration = detailedResult.Value.Duration
            };
        }
        else
        {
            var textResult = await _transcriptionEngine
                .TranscribeAsync(input.AudioStream, transcriptionArgs, cancellationToken)
                .ConfigureAwait(false);

            if (textResult.IsFailure)
            {
                AfferentAudioDiagnostics.TranscriptionFailed(_logger, textResult.FirstError.Code);
                return VKResult.Failure<VKAfferentAudioTranscript>(textResult.Errors);
            }

            var rawText = textResult.Value ?? string.Empty;
            var normalizedText = merged.TrimWhitespace ? rawText.Trim() : rawText;

            transcript = new VKAfferentAudioTranscript
            {
                Text = normalizedText,
                Language = transcriptionArgs.Language,
                Segments = [],
                Duration = input.DurationSeconds.HasValue
                    ? TimeSpan.FromSeconds(input.DurationSeconds.Value)
                    : TimeSpan.Zero
            };
        }

        if (transcript.IsEmpty)
        {
            AfferentAudioDiagnostics.EmptyTranscriptReceived(_logger);
            if (merged.FailOnEmptyTranscript)
            {
                return VKResult.Failure<VKAfferentAudioTranscript>(AfferentAudioErrors.EmptyTranscript);
            }
        }

        var elapsedMs = _timeProvider.GetElapsedTime(startTs).TotalMilliseconds;
        AfferentAudioDiagnostics.TranscriptionCompleted(_logger, elapsedMs, transcript.Text.Length, transcript.Segments.Count);

        return VKResult.Success(transcript);
    }

    private VKResult ValidateInput(VKAfferentAudioInput input)
    {
        if (!input.AudioStream.CanRead)
        {
            return VKResult.Failure(AfferentAudioErrors.AudioUnreadable);
        }

        if (input.DurationSeconds.HasValue && input.DurationSeconds.Value > _options.MaxAudioDurationSeconds)
        {
            return VKResult.Failure(AfferentAudioErrors.AudioTooLong);
        }

        if (input.AudioStream.CanSeek)
        {
            var remainingBytes = input.AudioStream.Length - input.AudioStream.Position;
            if (remainingBytes <= 0)
            {
                return VKResult.Failure(AfferentAudioErrors.AudioEmpty);
            }

            if (remainingBytes > _options.MaxAudioBytes)
            {
                return VKResult.Failure(AfferentAudioErrors.AudioTooLarge);
            }
        }

        return VKResult.Success();
    }
}
