#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Audio.Internal;

/// <summary>
/// Adapts Microsoft.Extensions.AI ISpeechToTextClient to the pure VK.Blocks.AI IVKTranscriptionEngine port.
/// Adheres to CS.01, CS.03.
/// </summary>
internal sealed class DefaultTranscriptionEngine : IVKTranscriptionEngine
{
    private readonly ISpeechToTextClient? _defaultClient;
    private readonly IServiceProvider _serviceProvider;
    private readonly VKTranscriptionOptions? _transcriptionOptions;
    private readonly VKAIMEAIOptions? _extensionsOptions;
    private readonly TimeProvider _timeProvider;

    [ActivatorUtilitiesConstructor]
    public DefaultTranscriptionEngine(
        IServiceProvider serviceProvider,
        VKTranscriptionOptions? transcriptionOptions = null,
        VKAIMEAIOptions? extensionsOptions = null,
        TimeProvider? timeProvider = null)
        : this(null, serviceProvider, transcriptionOptions, extensionsOptions, timeProvider)
    {
    }

    internal DefaultTranscriptionEngine(
        ISpeechToTextClient? client,
        IServiceProvider serviceProvider,
        VKTranscriptionOptions? transcriptionOptions = null,
        VKAIMEAIOptions? extensionsOptions = null,
        TimeProvider? timeProvider = null)
    {
        _defaultClient = client;
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        _transcriptionOptions = transcriptionOptions;
        _extensionsOptions = extensionsOptions ?? serviceProvider.GetService<VKAIMEAIOptions>();
        _timeProvider = timeProvider ?? serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
    }

    private ISpeechToTextClient ResolveClient(VKAIProviderType? provider)
    {
        if (provider.HasValue)
        {
            return _serviceProvider.GetKeyedService<ISpeechToTextClient>(provider.Value)
                ?? throw new NotSupportedException($"AI provider '{provider.Value}' is not configured.");
        }

        return _defaultClient
            ?? _serviceProvider.GetService<ISpeechToTextClient>()
            ?? throw new NotSupportedException("No default speech-to-text client is configured.");
    }

    public async Task<VKResult<string>> TranscribeAsync(
        Stream audioStream,
        VKTranscriptionArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioStream);

        ISpeechToTextClient? dynamicClient = null;
        try
        {
            var effectiveProvider = args?.Provider ?? _transcriptionOptions?.Provider;
            var options = BuildOptions(args, effectiveProvider);
            var dynamicResolved = await AIMEAIClientFactory.TryResolveDynamicSpeechToTextClientAsync(
                    effectiveProvider,
                    _extensionsOptions,
                    _serviceProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            dynamicClient = dynamicResolved?.Client;
            var client = dynamicClient ?? ResolveClient(effectiveProvider);
            var response = await client.GetTextAsync(audioStream, options, cancellationToken).ConfigureAwait(false);
            return VKResult.Success(response.Text ?? string.Empty);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<string>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
        finally
        {
            dynamicClient?.Dispose();
        }
    }

    public async Task<VKResult<VKTranscriptionResult>> TranscribeDetailedAsync(
        Stream audioStream,
        VKTranscriptionArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(audioStream);

        ISpeechToTextClient? dynamicClient = null;
        try
        {
            var effectiveProvider = args?.Provider ?? _transcriptionOptions?.Provider;
            var options = BuildOptions(args, effectiveProvider);
            var dynamicResolved = await AIMEAIClientFactory.TryResolveDynamicSpeechToTextClientAsync(
                    effectiveProvider,
                    _extensionsOptions,
                    _serviceProvider,
                    cancellationToken)
                .ConfigureAwait(false);
            dynamicClient = dynamicResolved?.Client;
            var client = dynamicClient ?? ResolveClient(effectiveProvider);
            var response = await client.GetTextAsync(audioStream, options, cancellationToken).ConfigureAwait(false);
            var duration = response.StartTime.HasValue && response.EndTime.HasValue && response.EndTime.Value >= response.StartTime.Value
                ? response.EndTime.Value - response.StartTime.Value
                : TimeSpan.Zero;

            IReadOnlyList<VKTranscriptionSegment> segments = [];
            if (response.AdditionalProperties is not null &&
                response.AdditionalProperties.TryGetValue("segments", out var rawSegments) &&
                rawSegments is IEnumerable<VKTranscriptionSegment> typedSegments)
            {
                segments = [.. typedSegments];
            }
            else if (response.StartTime.HasValue && response.EndTime.HasValue)
            {
                segments =
                [
                    new VKTranscriptionSegment
                    {
                        Start = response.StartTime.Value,
                        End = response.EndTime.Value,
                        Text = response.Text ?? string.Empty
                    }
                ];
            }

            string? detectedLanguage = null;
            if (response.AdditionalProperties is not null &&
                response.AdditionalProperties.TryGetValue("language", out var rawLang) &&
                rawLang is string langStr &&
                !string.IsNullOrWhiteSpace(langStr))
            {
                detectedLanguage = langStr;
            }

            var result = new VKTranscriptionResult
            {
                Text = response.Text ?? string.Empty,
                Language = detectedLanguage ?? options.SpeechLanguage,
                Duration = duration,
                Segments = segments
            };

            return VKResult.Success(result);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKTranscriptionResult>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
        finally
        {
            dynamicClient?.Dispose();
        }
    }

    private SpeechToTextOptions BuildOptions(VKTranscriptionArgs? args, VKAIProviderType? effectiveProvider)
    {
        var defaultTranscription = _transcriptionOptions;
        var options = new SpeechToTextOptions();
        var language = !string.IsNullOrEmpty(args?.Language) ? args.Language : defaultTranscription?.Language;
        if (!string.IsNullOrEmpty(language))
        {
            options.SpeechLanguage = language;
        }
        var modelId = !string.IsNullOrEmpty(args?.ModelId) ? args.ModelId : defaultTranscription?.ModelId;
        if (!string.IsNullOrEmpty(modelId))
        {
            options.ModelId = ResolveDeploymentIfMapped(modelId, effectiveProvider);
        }
        var temperature = args?.Temperature ?? defaultTranscription?.Temperature;
        if (temperature.HasValue)
        {
            options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            options.AdditionalProperties["temperature"] = temperature.Value;
        }

        var enableTimestamps = args?.EnableTimestamps ?? defaultTranscription?.EnableTimestamps;
        if (enableTimestamps.HasValue)
        {
            options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            options.AdditionalProperties["enable_timestamps"] = enableTimestamps.Value;
        }

        var enableDiarization = args?.EnableDiarization ?? defaultTranscription?.EnableDiarization;
        if (enableDiarization.HasValue)
        {
            options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            options.AdditionalProperties["enable_diarization"] = enableDiarization.Value;
        }

        var translate = args?.Translate ?? defaultTranscription?.Translate;
        if (translate.HasValue)
        {
            options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            options.AdditionalProperties["translate"] = translate.Value;
        }

        var responseFormat = !string.IsNullOrEmpty(args?.ResponseFormat) ? args.ResponseFormat : defaultTranscription?.ResponseFormat;
        if (!string.IsNullOrEmpty(responseFormat))
        {
            options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
            options.AdditionalProperties["response_format"] = responseFormat;
        }

        return options;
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
