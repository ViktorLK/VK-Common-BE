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
internal sealed class DefaultSpeechEngine : IVKSpeechEngine
{
    private readonly ITextToSpeechClient? _defaultClient;
    private readonly IServiceProvider _serviceProvider;
    private readonly VKSpeechOptions? _speechOptions;
    private readonly ILogger _logger;
    private readonly VKAIMEAIOptions? _extensionsOptions;
    private readonly TimeProvider _timeProvider;

    [ActivatorUtilitiesConstructor]
    public DefaultSpeechEngine(
        IServiceProvider serviceProvider,
        VKSpeechOptions? speechOptions = null,
        ILogger<DefaultSpeechEngine>? logger = null,
        VKAIMEAIOptions? extensionsOptions = null,
        TimeProvider? timeProvider = null)
        : this(null, serviceProvider, speechOptions, logger, extensionsOptions, timeProvider)
    {
    }

    internal DefaultSpeechEngine(
        ITextToSpeechClient? client,
        IServiceProvider serviceProvider,
        VKSpeechOptions? speechOptions = null,
        ILogger<DefaultSpeechEngine>? logger = null,
        VKAIMEAIOptions? extensionsOptions = null,
        TimeProvider? timeProvider = null)
    {
        _defaultClient = client;
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        _speechOptions = speechOptions;
        _logger = logger ?? (ILogger)NullLogger.Instance;
        _extensionsOptions = extensionsOptions ?? serviceProvider.GetService<VKAIMEAIOptions>();
        _timeProvider = timeProvider ?? serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
    }

    private ITextToSpeechClient ResolveClient(VKAIProviderType? provider)
    {
        if (provider.HasValue)
        {
            return _serviceProvider.GetKeyedService<ITextToSpeechClient>(provider.Value)
                ?? throw new NotSupportedException($"AI provider '{provider.Value}' is not configured.");
        }

        return _defaultClient
            ?? _serviceProvider.GetService<ITextToSpeechClient>()
            ?? throw new NotSupportedException("No default text-to-speech client is configured.");
    }

    private TextToSpeechOptions BuildOptions(VKSpeechArgs? args, out VKAIProviderType? effectiveProvider)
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

        effectiveProvider = args?.Provider ?? defaultSpeech?.Provider;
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

        var style = !string.IsNullOrEmpty(args?.Style) ? args.Style : defaultSpeech?.Style;
        if (!string.IsNullOrEmpty(style))
        {
            options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            options.AdditionalProperties["style"] = style;
        }

        return options;
    }

    public async Task<VKResult<VKSpeechResult>> GenerateSpeechAsync(
        string text,
        VKSpeechArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        ITextToSpeechClient? dynamicClient = null;
        try
        {
            var options = BuildOptions(args, out var effectiveProvider);
            var dynamicResolved = await AIMEAIClientFactory.TryResolveDynamicTextToSpeechClientAsync(
                    effectiveProvider,
                    _extensionsOptions,
                    _serviceProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            dynamicClient = dynamicResolved?.Client;
            var client = dynamicClient ?? ResolveClient(effectiveProvider);
            var response = await client.GetAudioAsync(text, options, cancellationToken).ConfigureAwait(false);
            Stream stream = Stream.Null;
            string? mediaType = null;

            if (response.Contents is not null)
            {
                foreach (var content in response.Contents)
                {
                    if (content is DataContent dataContent && dataContent.Data.Length > 0)
                    {
                        stream = new MemoryStream(dataContent.Data.ToArray());
                        mediaType = dataContent.MediaType;
                        break;
                    }
                }
            }

            if (ReferenceEquals(stream, Stream.Null))
            {
                return VKResult.Failure<VKSpeechResult>(VKAIErrors.AudioSynthesisFailed);
            }

            var metadata = new Dictionary<string, object>
            {
                ["ModelId"] = response.ModelId ?? string.Empty,
                ["ResponseId"] = response.ResponseId ?? string.Empty
            };

            if (!string.IsNullOrWhiteSpace(mediaType))
            {
                metadata["contentType"] = mediaType;
            }

            var result = new VKSpeechResult
            {
                Stream = stream,
                CharacterCount = text.Length,
                Metadata = metadata
            };

            return VKResult.Success(result);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKSpeechResult>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
        finally
        {
            dynamicClient?.Dispose();
        }
    }

    public async Task<VKResult<VKSpeechResult>> SynthesizeStreamAsync(
        string text,
        VKSpeechArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        ITextToSpeechClient? dynamicClient = null;
        var ownershipTransferred = false;
        try
        {
            var options = BuildOptions(args, out var effectiveProvider);
            var dynamicResolved = await AIMEAIClientFactory.TryResolveDynamicTextToSpeechClientAsync(
                    effectiveProvider,
                    _extensionsOptions,
                    _serviceProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            dynamicClient = dynamicResolved?.Client;
            var client = dynamicClient ?? ResolveClient(effectiveProvider);

            var streamingClient = ResolveStreamingClient(client);
            if (streamingClient is not null)
            {
                var streamResponse = await streamingClient
                    .SynthesizeStreamAsync(text, options, cancellationToken)
                    .ConfigureAwait(false);

#pragma warning disable CA2000 // Ownership of the returned stream is transferred to the caller via VKSpeechResult.Stream
                Stream outputStream = dynamicClient is not null
                    ? new OwnedResourceAudioStream(streamResponse.AudioStream, dynamicClient)
                    : streamResponse.AudioStream;
#pragma warning restore CA2000
                ownershipTransferred = dynamicClient is not null;

                var metadata = new Dictionary<string, object>
                {
                    ["ModelId"] = streamResponse.ModelId ?? string.Empty,
                    ["ResponseId"] = streamResponse.ResponseId ?? string.Empty
                };

                if (!string.IsNullOrWhiteSpace(streamResponse.MediaType))
                {
                    metadata["contentType"] = streamResponse.MediaType;
                }

                return VKResult.Success(new VKSpeechResult
                {
                    Stream = outputStream,
                    CharacterCount = text.Length,
                    Metadata = metadata
                });
            }

            // Smooth fallback for non-streaming providers (e.g., Google / OpenAI): buffer into MemoryStream.
            var response = await client.GetAudioAsync(text, options, cancellationToken).ConfigureAwait(false);
            Stream fallbackStream = Stream.Null;
            string? mediaType = null;

            if (response.Contents is not null)
            {
                foreach (var content in response.Contents)
                {
                    if (content is DataContent dataContent && dataContent.Data.Length > 0)
                    {
                        fallbackStream = new MemoryStream(dataContent.Data.ToArray());
                        mediaType = dataContent.MediaType;
                        break;
                    }
                }
            }

            if (ReferenceEquals(fallbackStream, Stream.Null))
            {
                return VKResult.Failure<VKSpeechResult>(VKAIErrors.AudioSynthesisFailed);
            }

            var fallbackMetadata = new Dictionary<string, object>
            {
                ["ModelId"] = response.ModelId ?? string.Empty,
                ["ResponseId"] = response.ResponseId ?? string.Empty
            };

            if (!string.IsNullOrWhiteSpace(mediaType))
            {
                fallbackMetadata["contentType"] = mediaType;
            }

            return VKResult.Success(new VKSpeechResult
            {
                Stream = fallbackStream,
                CharacterCount = text.Length,
                Metadata = fallbackMetadata
            });
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKSpeechResult>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
        finally
        {
            if (!ownershipTransferred)
            {
                dynamicClient?.Dispose();
            }
        }
    }

    private static IVKStreamingSpeechClient? ResolveStreamingClient(ITextToSpeechClient client)
    {
        if (client is IVKStreamingSpeechClient direct && direct.SupportsStreaming)
        {
            return direct;
        }

        if (client.GetService(typeof(IVKStreamingSpeechClient)) is IVKStreamingSpeechClient nested && nested.SupportsStreaming)
        {
            return nested;
        }

        return null;
    }

    public async IAsyncEnumerable<VKResult<byte[]>> StreamSpeechAsync(
        string text,
        VKSpeechArgs? args = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(text);

        var traceId = Activity.Current?.TraceId.ToString();
        ITextToSpeechClient? dynamicClient = null;
        IAsyncEnumerator<TextToSpeechResponseUpdate>? enumerator = null;
        Exception? caughtInitException = null;
        try
        {
            var options = BuildOptions(args, out var effectiveProvider);
            var dynamicResolved = await AIMEAIClientFactory.TryResolveDynamicTextToSpeechClientAsync(
                    effectiveProvider,
                    _extensionsOptions,
                    _serviceProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            dynamicClient = dynamicResolved?.Client;
            var client = dynamicClient ?? ResolveClient(effectiveProvider);
            enumerator = client.GetStreamingAudioAsync(text, options, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            dynamicClient?.Dispose();
            dynamicClient = null;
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
            dynamicClient?.Dispose();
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

            dynamicClient?.Dispose();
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
