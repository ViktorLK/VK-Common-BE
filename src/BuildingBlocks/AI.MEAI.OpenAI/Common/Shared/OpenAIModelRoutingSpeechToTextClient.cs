#pragma warning disable MEAI001

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Audio;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Routes per-request <see cref="SpeechToTextOptions.ModelId"/> overrides and translates
/// <c>AdditionalProperties["temperature"]</c> into OpenAI <see cref="AudioTranscriptionOptions.Temperature"/>.
/// </summary>
internal sealed class OpenAIModelRoutingSpeechToTextClient : DelegatingSpeechToTextClient
{
    private const int MaxCachedClients = 64;

    private readonly OpenAIClient _rootClient;
    private readonly VKAIMEAIProviderSettings _providerSettings;
    private readonly string _defaultModel;
    private readonly ConcurrentDictionary<string, ISpeechToTextClient> _clients = new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    public OpenAIModelRoutingSpeechToTextClient(
        OpenAIClient rootClient,
        VKAIMEAIProviderSettings providerSettings,
        string defaultModel,
        ISpeechToTextClient defaultClient)
        : base(VKGuard.NotNull(defaultClient))
    {
        _rootClient = VKGuard.NotNull(rootClient);
        _providerSettings = VKGuard.NotNull(providerSettings);
        _defaultModel = VKGuard.NotNullOrWhiteSpace(defaultModel);
    }

    public override async Task<SpeechToTextResponse> GetTextAsync(
        Stream audioSpeechStream,
        SpeechToTextOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            var preparedOptions = PrepareOptions(options);
            return await targetClient.GetTextAsync(audioSpeechStream, preparedOptions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (isEphemeral)
            {
                targetClient.Dispose();
            }
        }
    }

    public override async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
        Stream audioSpeechStream,
        SpeechToTextOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            var preparedOptions = PrepareOptions(options);
            await foreach (var update in targetClient
                .GetStreamingTextAsync(audioSpeechStream, preparedOptions, cancellationToken)
                .ConfigureAwait(false))
            {
                yield return update;
            }
        }
        finally
        {
            if (isEphemeral)
            {
                targetClient.Dispose();
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            foreach (var (_, client) in _clients)
            {
                client.Dispose();
            }

            _clients.Clear();
        }

        base.Dispose(disposing);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of created STT clients is stored in _clients or disposed by the caller when ephemeral.")]
    private (ISpeechToTextClient Client, bool IsEphemeral) ResolveClient(SpeechToTextOptions? options)
    {
        if (string.IsNullOrWhiteSpace(options?.ModelId))
        {
            return (InnerClient, false);
        }

        var targetModel = _providerSettings.ResolveModelOrDeployment(options.ModelId) ?? options.ModelId;
        if (string.IsNullOrWhiteSpace(targetModel) ||
            string.Equals(targetModel, _defaultModel, StringComparison.OrdinalIgnoreCase))
        {
            return (InnerClient, false);
        }

        if (_clients.TryGetValue(targetModel, out var cached))
        {
            return (cached, false);
        }

        var created = _rootClient.GetAudioClient(targetModel).AsISpeechToTextClient();
        if (_clients.Count < MaxCachedClients)
        {
            if (_clients.TryAdd(targetModel, created))
            {
                return (created, false);
            }

            created.Dispose();
            if (_clients.TryGetValue(targetModel, out var winner))
            {
                return (winner, false);
            }
        }

        return (created, true);
    }

    private static SpeechToTextOptions? PrepareOptions(SpeechToTextOptions? options)
    {
        if (options?.AdditionalProperties is null ||
            !options.AdditionalProperties.TryGetValue("temperature", out var tempObj) ||
            !TryParseTemperature(tempObj, out float temperature))
        {
            return options;
        }

        var cloned = options.Clone();
        var existingFactory = cloned.RawRepresentationFactory;
        cloned.RawRepresentationFactory = client =>
        {
            var transcriptionOptions = existingFactory?.Invoke(client) as AudioTranscriptionOptions
                ?? new AudioTranscriptionOptions();
            transcriptionOptions.Temperature ??= temperature;
            return transcriptionOptions;
        };

        return cloned;
    }

    private static bool TryParseTemperature(object? rawValue, out float temperature)
    {
        switch (rawValue)
        {
            case float f when float.IsFinite(f):
                temperature = f;
                return true;
            case double d when double.IsFinite(d):
                temperature = (float)d;
                return true;
            case int i:
                temperature = i;
                return true;
            case decimal m:
                temperature = (float)m;
                return true;
            default:
                temperature = default;
                return false;
        }
    }
}
