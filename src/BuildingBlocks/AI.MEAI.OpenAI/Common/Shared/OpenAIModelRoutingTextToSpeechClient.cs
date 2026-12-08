#pragma warning disable MEAI001

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Audio;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Routes per-request <see cref="TextToSpeechOptions.ModelId"/> overrides and translates
/// <c>AdditionalProperties["format"]</c> into OpenAI <see cref="SpeechGenerationOptions.ResponseFormat"/>.
/// </summary>
internal sealed class OpenAIModelRoutingTextToSpeechClient : DelegatingTextToSpeechClient
{
    private const int MaxCachedClients = 64;

    private readonly OpenAIClient _rootClient;
    private readonly VKAIMEAIProviderSettings _providerSettings;
    private readonly string _defaultModel;
    private readonly ConcurrentDictionary<string, ITextToSpeechClient> _clients = new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    public OpenAIModelRoutingTextToSpeechClient(
        OpenAIClient rootClient,
        VKAIMEAIProviderSettings providerSettings,
        string defaultModel,
        ITextToSpeechClient defaultClient)
        : base(VKGuard.NotNull(defaultClient))
    {
        _rootClient = VKGuard.NotNull(rootClient);
        _providerSettings = VKGuard.NotNull(providerSettings);
        _defaultModel = VKGuard.NotNullOrWhiteSpace(defaultModel);
    }

    public override async Task<TextToSpeechResponse> GetAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            var preparedOptions = PrepareOptions(options);
            return await targetClient.GetAudioAsync(text, preparedOptions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (isEphemeral)
            {
                targetClient.Dispose();
            }
        }
    }

    public override async IAsyncEnumerable<TextToSpeechResponseUpdate> GetStreamingAudioAsync(
        string text,
        TextToSpeechOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            var preparedOptions = PrepareOptions(options);
            await foreach (var update in targetClient
                .GetStreamingAudioAsync(text, preparedOptions, cancellationToken)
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
        Justification = "Ownership of created TTS clients is stored in _clients or disposed by the caller when ephemeral.")]
    private (ITextToSpeechClient Client, bool IsEphemeral) ResolveClient(TextToSpeechOptions? options)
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

        var created = _rootClient.GetAudioClient(targetModel).AsITextToSpeechClient();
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

    private static TextToSpeechOptions? PrepareOptions(TextToSpeechOptions? options)
    {
        if (options?.AdditionalProperties is null ||
            !options.AdditionalProperties.TryGetValue("format", out var formatObj) ||
            formatObj is not string rawFormat ||
            !TryParseSpeechFormat(rawFormat, out var speechFormat))
        {
            return options;
        }

        var cloned = options.Clone();
        var existingFactory = cloned.RawRepresentationFactory;
        cloned.RawRepresentationFactory = client =>
        {
            var speechOptions = existingFactory?.Invoke(client) as SpeechGenerationOptions
                ?? new SpeechGenerationOptions();
            speechOptions.ResponseFormat ??= speechFormat;
            return speechOptions;
        };

        return cloned;
    }

    private static bool TryParseSpeechFormat(string rawFormat, out GeneratedSpeechFormat format)
    {
        switch (rawFormat.Trim().ToLowerInvariant())
        {
            case "mp3":
                format = GeneratedSpeechFormat.Mp3;
                return true;
            case "opus":
                format = GeneratedSpeechFormat.Opus;
                return true;
            case "aac":
                format = GeneratedSpeechFormat.Aac;
                return true;
            case "flac":
                format = GeneratedSpeechFormat.Flac;
                return true;
            case "wav":
                format = GeneratedSpeechFormat.Wav;
                return true;
            case "pcm":
                format = GeneratedSpeechFormat.Pcm;
                return true;
            default:
                format = default;
                return false;
        }
    }
}
