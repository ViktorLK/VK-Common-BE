using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Mscc.GenerativeAI;
using Mscc.GenerativeAI.Microsoft;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Google.Common.Shared;

/// <summary>
/// Routes per-request <see cref="ChatOptions.ModelId"/> overrides to the corresponding <see cref="GeminiChatClient"/>
/// while ensuring <c>Mscc.GenerativeAI</c> internal retries remain disabled even when <see cref="ChatOptions.AdditionalProperties"/>
/// contains caller-supplied retry keys.
/// </summary>
internal sealed class GoogleRoutingChatClient : DelegatingChatClient
{
    private const int MaxCachedModelClients = 64;

    private readonly GoogleAI _googleAi;
    private readonly string _defaultModelId;
    private readonly ConcurrentDictionary<string, IChatClient> _modelClients = new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    public GoogleRoutingChatClient(GoogleAI googleAi, string defaultModelId, IChatClient defaultClient)
        : base(VKGuard.NotNull(defaultClient))
    {
        _googleAi = VKGuard.NotNull(googleAi);
        _defaultModelId = NormalizeModelName(VKGuard.NotNullOrWhiteSpace(defaultModelId));
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            var preparedOptions = PrepareGeminiOptions(options);
            return await targetClient.GetResponseAsync(messages, preparedOptions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (isEphemeral)
            {
                targetClient.Dispose();
            }
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            var preparedOptions = PrepareGeminiOptions(options);
            await foreach (var update in targetClient
                .GetStreamingResponseAsync(messages, preparedOptions, cancellationToken)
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
            foreach (var (_, client) in _modelClients)
            {
                client.Dispose();
            }

            _modelClients.Clear();
        }

        base.Dispose(disposing);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of created GeminiChatClient instances is stored in _modelClients or disposed by the caller when ephemeral.")]
    private (IChatClient Client, bool IsEphemeral) ResolveClient(ChatOptions? options)
    {
        if (string.IsNullOrWhiteSpace(options?.ModelId))
        {
            return (InnerClient, false);
        }

        var targetModel = NormalizeModelName(options.ModelId);
        if (string.IsNullOrWhiteSpace(targetModel) ||
            string.Equals(targetModel, _defaultModelId, StringComparison.OrdinalIgnoreCase))
        {
            return (InnerClient, false);
        }

        if (_modelClients.TryGetValue(targetModel, out var cached))
        {
            return (cached, false);
        }

        var generativeModel = _googleAi.GenerativeModel(targetModel);
        generativeModel.UseServerSentEventsFormat = true;
        var created = new GeminiChatClient(generativeModel);

        if (_modelClients.Count < MaxCachedModelClients)
        {
            if (_modelClients.TryAdd(targetModel, created))
            {
                return (created, false);
            }

            created.Dispose();
            if (_modelClients.TryGetValue(targetModel, out var winner))
            {
                return (winner, false);
            }
        }

        return (created, true);
    }

    private static ChatOptions? PrepareGeminiOptions(ChatOptions? options)
    {
        if (options is null)
        {
            return null;
        }

        bool hasAdditionalProps = options.AdditionalProperties is { Count: > 0 };
        ChatResponseFormatJson? jsonFormat = options.ResponseFormat as ChatResponseFormatJson;
        bool hasJsonSchema = jsonFormat?.Schema is not null;

        if (!hasAdditionalProps && !hasJsonSchema)
        {
            return options;
        }

        var cloned = options.Clone();

        if (jsonFormat is { Schema: { } rawSchema })
        {
            var sanitizedText = GoogleSchemaSanitizer.Sanitize(rawSchema.GetRawText());
            using var doc = JsonDocument.Parse(sanitizedText);
            var sanitizedSchema = doc.RootElement.Clone();
            var existingFactory = cloned.RawRepresentationFactory;

            // Prevent Mscc.GenerativeAI.Microsoft from populating both mutually-exclusive ResponseSchema and ResponseJsonSchema.
            cloned.ResponseFormat = null;
            cloned.RawRepresentationFactory = client =>
            {
                var request = existingFactory?.Invoke(client) as Mscc.GenerativeAI.Types.GenerateContentRequest
                    ?? new Mscc.GenerativeAI.Types.GenerateContentRequest();
                request.GenerationConfig ??= new Mscc.GenerativeAI.Types.GenerationConfig();
                request.GenerationConfig.ResponseMimeType = "application/json";
                request.GenerationConfig.ResponseJsonSchema = sanitizedSchema;
                request.GenerationConfig.ResponseSchema = null;
                return request;
            };
        }

        if (cloned.AdditionalProperties is { Count: > 0 })
        {
            // [MEG-01] Unconditionally override any caller-supplied retry keys so Mscc.GenerativeAI never retries internally.
            cloned.AdditionalProperties["RetryMaximum"] = 1;
            cloned.AdditionalProperties["RetryStatusCodes"] = Array.Empty<int>();
        }

        return cloned;
    }

    private static string NormalizeModelName(string modelId)
    {
        var trimmed = modelId.Trim();
        return trimmed.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
            ? trimmed["models/".Length..]
            : trimmed;
    }
}
