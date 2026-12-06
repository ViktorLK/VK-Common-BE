#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Audio.Internal;

/// <summary>
/// Adapts Microsoft.Extensions.AI ITextToSpeechClient to the pure VK.Blocks.AI IVKSpeechEngine port.
/// Adheres to CS.01, CS.03.
/// </summary>
internal sealed class DefaultSpeechEngine(
    ITextToSpeechClient client,
    IServiceProvider serviceProvider,
    VKSpeechOptions? speechOptions = null,
    ILogger<DefaultSpeechEngine>? logger = null,
    VKAIMEAIOptions? extensionsOptions = null,
    TimeProvider? timeProvider = null) : IVKSpeechEngine
{
    private readonly ITextToSpeechClient _defaultClient = VKGuard.NotNull(client);
    private readonly IServiceProvider _serviceProvider = VKGuard.NotNull(serviceProvider);
    private readonly VKSpeechOptions? _speechOptions = speechOptions;
    private readonly ILogger _logger = logger ?? (ILogger)NullLogger.Instance;
    private readonly VKAIMEAIOptions? _extensionsOptions = extensionsOptions ?? serviceProvider.GetService<VKAIMEAIOptions>();
    private readonly TimeProvider _timeProvider = timeProvider ?? serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;

    private ITextToSpeechClient ResolveClient(VKAIProviderType? provider)
    {
        if (provider.HasValue)
        {
            return _serviceProvider.GetKeyedService<ITextToSpeechClient>(provider.Value)
                ?? throw new NotSupportedException($"AI provider '{provider.Value}' is not configured.");
        }
        return _defaultClient;
    }

    public async Task<VKResult<VKSpeechResult>> GenerateSpeechAsync(
        string text,
        VKSpeechArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        try
        {
            var defaultSpeech = _speechOptions;
            var options = new TextToSpeechOptions();
            var voice = !string.IsNullOrEmpty(args?.Voice) ? args.Voice : defaultSpeech?.Voice;
            if (!string.IsNullOrEmpty(voice))
            {
                options.VoiceId = voice;
            }
            var speed = args?.Speed ?? defaultSpeech?.Speed;
            if (speed.HasValue)
            {
                options.Speed = speed.Value;
            }
            var pitch = args?.Pitch ?? defaultSpeech?.Pitch;
            if (pitch.HasValue)
            {
                options.Pitch = pitch.Value;
            }
            var effectiveProvider = args?.Provider ?? defaultSpeech?.Provider;
            var modelId = !string.IsNullOrEmpty(args?.ModelId) ? args.ModelId : defaultSpeech?.ModelId;
            if (!string.IsNullOrEmpty(modelId))
            {
                options.ModelId = ResolveDeploymentIfMapped(modelId, effectiveProvider);
            }
            var audioFormat = !string.IsNullOrEmpty(args?.AudioFormat) ? args.AudioFormat : defaultSpeech?.AudioFormat;
            if (!string.IsNullOrEmpty(audioFormat))
            {
                options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
                options.AdditionalProperties["format"] = audioFormat;
            }

            var client = ResolveClient(effectiveProvider);
            var response = await client.GetAudioAsync(text, options, cancellationToken).ConfigureAwait(false);
            Stream stream = Stream.Null;

            if (response.Contents is not null)
            {
                foreach (var content in response.Contents)
                {
                    if (content is DataContent dataContent && dataContent.Data.Length > 0)
                    {
                        stream = new MemoryStream(dataContent.Data.ToArray());
                        break;
                    }
                }
            }

            if (ReferenceEquals(stream, Stream.Null))
            {
                return VKResult.Failure<VKSpeechResult>(VKAIErrors.AudioSynthesisFailed);
            }

            var result = new VKSpeechResult
            {
                Stream = stream,
                CharacterCount = text.Length,
                Metadata = new Dictionary<string, object>
                {
                    ["ModelId"] = response.ModelId ?? string.Empty,
                    ["ResponseId"] = response.ResponseId ?? string.Empty
                }
            };

            return VKResult.Success(result);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKSpeechResult>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
    }

    public async IAsyncEnumerable<VKResult<byte[]>> StreamSpeechAsync(
        string text,
        VKSpeechArgs? args = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        var traceId = Activity.Current?.TraceId.ToString();
        IAsyncEnumerator<TextToSpeechResponseUpdate>? enumerator = null;
        Exception? caughtInitException = null;
        try
        {
            var defaultSpeech = _speechOptions;
            var options = new TextToSpeechOptions();
            var voice = !string.IsNullOrEmpty(args?.Voice) ? args.Voice : defaultSpeech?.Voice;
            if (!string.IsNullOrEmpty(voice))
            {
                options.VoiceId = voice;
            }
            var speed = args?.Speed ?? defaultSpeech?.Speed;
            if (speed.HasValue)
            {
                options.Speed = speed.Value;
            }
            var pitch = args?.Pitch ?? defaultSpeech?.Pitch;
            if (pitch.HasValue)
            {
                options.Pitch = pitch.Value;
            }
            var effectiveProvider = args?.Provider ?? defaultSpeech?.Provider;
            var modelId = !string.IsNullOrEmpty(args?.ModelId) ? args.ModelId : defaultSpeech?.ModelId;
            if (!string.IsNullOrEmpty(modelId))
            {
                options.ModelId = ResolveDeploymentIfMapped(modelId, effectiveProvider);
            }
            var audioFormat = !string.IsNullOrEmpty(args?.AudioFormat) ? args.AudioFormat : defaultSpeech?.AudioFormat;
            if (!string.IsNullOrEmpty(audioFormat))
            {
                options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
                options.AdditionalProperties["format"] = audioFormat;
            }

            var client = ResolveClient(effectiveProvider);
            enumerator = client.GetStreamingAudioAsync(text, options, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.SpeechStreamingFailed(ex, traceId);
            caughtInitException = ex;
        }

        if (caughtInitException is not null)
        {
            yield return AIMEAIErrorMapper.MapToResult<byte[]>(caughtInitException, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
            yield break;
        }

        if (enumerator is null)
        {
            yield break;
        }

        try
        {
            while (true)
            {
                bool hasNext;
                TextToSpeechResponseUpdate update;
                Exception? moveException = null;

                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    update = hasNext ? enumerator.Current : null!;
                }
                catch (Exception ex)
                {
                    _logger.SpeechStreamingFailed(ex, traceId);
                    moveException = ex;
                    hasNext = false;
                    update = null!;
                }

                if (moveException is not null)
                {
                    yield return AIMEAIErrorMapper.MapToResult<byte[]>(moveException, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
                    yield break;
                }

                if (!hasNext)
                {
                    break;
                }

                if (update.Contents is not null)
                {
                    foreach (var content in update.Contents)
                    {
                        if (content is DataContent dataContent && dataContent.Data.Length > 0)
                        {
                            yield return VKResult.Success(dataContent.Data.ToArray());
                        }
                    }
                }
            }
        }
        finally
        {
            try
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Suppress disposal exceptions on abort
            }
        }
    }

    public Task<VKResult<IReadOnlyList<VKAudioVoice>>> GetVoicesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<VKAudioVoice> defaultVoice =
        [
            new VKAudioVoice { Id = "alloy", Name = "Alloy", Locale = "en-US" },
            new VKAudioVoice { Id = "echo", Name = "Echo", Locale = "en-US" },
            new VKAudioVoice { Id = "fable", Name = "Fable", Locale = "en-US" },
            new VKAudioVoice { Id = "onyx", Name = "Onyx", Locale = "en-US" },
            new VKAudioVoice { Id = "nova", Name = "Nova", Locale = "en-US" },
            new VKAudioVoice { Id = "shimmer", Name = "Shimmer", Locale = "en-US" }
        ];

        return Task.FromResult(VKResult.Success(defaultVoice));
    }

    private string? ResolveDeploymentIfMapped(string? modelId, VKAIProviderType? provider)
    {
        if (string.IsNullOrWhiteSpace(modelId) ||
            _extensionsOptions is null ||
            _extensionsOptions.ProviderSettings.Count == 0)
        {
            return modelId;
        }

        var providerSettings = VKAIMEAIBlock.ResolveProviderOptions(_extensionsOptions, provider);
        return providerSettings.ResolveModelOrDeployment(modelId) ?? modelId;
    }
}
