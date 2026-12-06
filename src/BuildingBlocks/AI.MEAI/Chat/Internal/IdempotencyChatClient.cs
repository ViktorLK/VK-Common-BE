using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Chat.Internal;

/// <summary>
/// Intercepts chat messages and provides deterministic caching and TurnId-based idempotency using IVKAICache.
/// Adheres to FS-06 and ARCH-12.
/// </summary>
internal sealed class IdempotencyChatClient(
    IChatClient innerClient,
    IVKAICache cache,
    IVKJsonSerializer serializer)
    : DelegatingChatClient(innerClient)
{
    private const int MaxBufferedStreamingUpdates = 4096;

    private readonly IVKAICache _cache = VKGuard.NotNull(cache);
    private readonly IVKJsonSerializer _serializer = VKGuard.NotNull(serializer);
    private readonly ConcurrentDictionary<string, Lazy<Task<ChatResponse>>> _inFlight = new(StringComparer.Ordinal);

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = ComputeCacheKey(messages, options);
        var cached = await _cache.GetAsync(cacheKey, cancellationToken).ConfigureAwait(false);
        if (cached.IsSuccess && !string.IsNullOrEmpty(cached.Value))
        {
            var deserialized = TryDeserialize(cached.Value);
            if (deserialized is not null)
            {
                return deserialized.ToChatResponse();
            }
        }

        // Coalesce concurrent in-flight calls sharing the same cacheKey / TurnId (Single-Flight).
        Lazy<Task<ChatResponse>>? createdLazy = null;
        Lazy<Task<ChatResponse>> inFlightLazy = _inFlight.GetOrAdd(
            cacheKey,
            _ =>
            {
                createdLazy = new Lazy<Task<ChatResponse>>(
                    () => ExecuteAndCacheAsync(cacheKey, messages, options, cancellationToken),
                    LazyThreadSafetyMode.ExecutionAndPublication);
                return createdLazy;
            });

        try
        {
            return await inFlightLazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(inFlightLazy, createdLazy))
            {
                _inFlight.TryRemove(KeyValuePair.Create(cacheKey, inFlightLazy));
            }
        }
    }

    private async Task<ChatResponse> ExecuteAndCacheAsync(
        string cacheKey,
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        if (response is not null)
        {
            var dto = ChatResponseDto.FromChatResponse(response);
            var serialized = _serializer.Serialize(dto);
            await _cache.SetAsync(cacheKey, serialized, cancellationToken).ConfigureAwait(false);
        }

        return response!;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var cacheKey = ComputeCacheKey(messages, options);
        var cached = await _cache.GetAsync(cacheKey, cancellationToken).ConfigureAwait(false);
        if (cached.IsSuccess && !string.IsNullOrEmpty(cached.Value))
        {
            var deserialized = TryDeserialize(cached.Value);
            if (deserialized is not null)
            {
                var cachedResp = deserialized.ToChatResponse();
                var targetMsg = cachedResp.Messages.LastOrDefault(m => m.Role == ChatRole.Assistant)
                    ?? cachedResp.Messages.LastOrDefault();
                var contents = targetMsg?.Contents is not null
                    ? new List<AIContent>(targetMsg.Contents)
                    : [];

                if (cachedResp.Usage is not null)
                {
                    contents.Add(new UsageContent(cachedResp.Usage));
                }

                yield return new ChatResponseUpdate(targetMsg?.Role ?? ChatRole.Assistant, contents)
                {
                    ResponseId = cachedResp.ResponseId,
                    ModelId = cachedResp.ModelId,
                    CreatedAt = cachedResp.CreatedAt,
                    FinishReason = cachedResp.FinishReason
                };
                yield break;
            }
        }

        var updates = new List<ChatResponseUpdate>();
        var exceededBuffer = false;
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken).ConfigureAwait(false))
        {
            if (!exceededBuffer)
            {
                if (updates.Count < MaxBufferedStreamingUpdates)
                {
                    updates.Add(update);
                }
                else
                {
                    exceededBuffer = true;
                    updates.Clear();
                }
            }

            yield return update;
        }

        if (!exceededBuffer && updates.Count > 0)
        {
            try
            {
                var response = updates.ToChatResponse();
                var dto = ChatResponseDto.FromChatResponse(response);
                var serialized = _serializer.Serialize(dto);
                await _cache.SetAsync(cacheKey, serialized, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Post-yield cache write failures must not fail an already completed stream.
            }
        }
    }

    private ChatResponseDto? TryDeserialize(string json)
    {
        try
        {
            return _serializer.Deserialize<ChatResponseDto>(json);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private string ComputeCacheKey(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var scopePartition = ExtractScopePartition(options);
        var messageHash = ComputeMessageHash(messages);

        // Check for explicit TurnId/IdempotencyKey in AdditionalProperties (FS-06, G4)
        // Outer tool-loop iterations carry tool messages/calls; scope them distinctly from the initial logical call.
        if (options?.AdditionalProperties is not null)
        {
            var isToolLoopIteration = HasToolLoopMessages(messages);
            if (options.AdditionalProperties.TryGetValue("vk.turnId", out var turnIdVal) &&
                turnIdVal is string turnIdStr &&
                !string.IsNullOrWhiteSpace(turnIdStr))
            {
                var model = options.ModelId ?? "default";
                return isToolLoopIteration
                    ? $"ai:idempotency:turn:{scopePartition}:{turnIdStr}:{model}:{messageHash}"
                    : $"ai:idempotency:turn:{scopePartition}:{turnIdStr}:{model}";
            }
            if (options.AdditionalProperties.TryGetValue("IdempotencyKey", out var ikVal) &&
                ikVal is string ikStr &&
                !string.IsNullOrWhiteSpace(ikStr))
            {
                var model = options.ModelId ?? "default";
                return isToolLoopIteration
                    ? $"ai:idempotency:key:{scopePartition}:{ikStr}:{model}:{messageHash}"
                    : $"ai:idempotency:key:{scopePartition}:{ikStr}:{model}";
            }
        }

        var sb = new StringBuilder();
        sb.Append("scope:").Append(scopePartition).Append(';');
        sb.Append("model:").Append(options?.ModelId ?? "default").Append(';');
        sb.Append("instructions:").Append(options?.Instructions ?? string.Empty).Append(';');
        sb.Append("temp:").Append(options?.Temperature?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("topP:").Append(options?.TopP?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("topK:").Append(options?.TopK?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("maxOut:").Append(options?.MaxOutputTokens?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("freqPen:").Append(options?.FrequencyPenalty?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("presPen:").Append(options?.PresencePenalty?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("seed:").Append(options?.Seed?.ToString(CultureInfo.InvariantCulture) ?? "default").Append(';');
        sb.Append("multiTool:").Append(options?.AllowMultipleToolCalls?.ToString() ?? "default").Append(';');

        if (options?.AdditionalProperties is not null &&
            options.AdditionalProperties.TryGetValue("vk.autoInvokeTools", out var autoInvoke))
        {
            sb.Append("autoInvoke:").Append(autoInvoke).Append(';');
        }

        if (options?.ToolMode is not null)
        {
            sb.Append("toolMode:").Append(options.ToolMode).Append(';');
        }

        if (options?.StopSequences is { Count: > 0 })
        {
            sb.Append("stops:").Append(string.Join('|', options.StopSequences)).Append(';');
        }

        if (options?.ResponseFormat is ChatResponseFormatJson jsonFormat)
        {
            sb.Append("format:json:")
              .Append(jsonFormat.SchemaName ?? string.Empty).Append(':')
              .Append(jsonFormat.SchemaDescription ?? string.Empty).Append(':')
              .Append(jsonFormat.Schema?.GetRawText() ?? string.Empty)
              .Append(';');
        }
        else if (options?.ResponseFormat is not null)
        {
            sb.Append("format:").Append(options.ResponseFormat.GetType().FullName).Append(';');
        }

        if (options?.Tools is not null && options.Tools.Count > 0)
        {
            sb.Append("tools:");
            foreach (var tool in options.Tools)
            {
                sb.Append(tool.Name).Append(':').Append(tool.Description ?? string.Empty);
                if (tool is AIFunction af)
                {
                    sb.Append(':').Append(af.JsonSchema.GetRawText());
                }

                sb.Append(',');
            }

            sb.Append(';');
        }

        sb.Append("msgs:").Append(messageHash);

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return $"ai:chat:cache:{scopePartition}:{Convert.ToHexString(hashBytes)}";
    }

    private static string ExtractScopePartition(ChatOptions? options)
    {
        if (options?.AdditionalProperties is null)
        {
            return "global";
        }

        string? scopePart = null;
        if (options.AdditionalProperties.TryGetValue("ScopeKey", out var scopeObj))
        {
            if (scopeObj is VKAIScopeKey sk)
            {
                scopePart = $"sk:{sk.Value}";
            }
            else if (scopeObj is string s && !string.IsNullOrWhiteSpace(s))
            {
                scopePart = $"sk:{s}";
            }
        }

        if (options.AdditionalProperties.TryGetValue("TenantId", out var tenantObj) &&
            tenantObj is string tenantId &&
            !string.IsNullOrWhiteSpace(tenantId))
        {
            var tenantPart = $"t:{tenantId}";
            scopePart = scopePart is not null ? $"{scopePart}:{tenantPart}" : tenantPart;
        }

        if (options.AdditionalProperties.TryGetValue("CorrelationTags", out var tagsObj) &&
            tagsObj is VKAICorrelationTags tags &&
            (!string.IsNullOrWhiteSpace(tags.SessionId) || !string.IsNullOrWhiteSpace(tags.AgentId)))
        {
            var sessionAgent = $"s:{tags.SessionId ?? string.Empty}:a:{tags.AgentId ?? string.Empty}";
            return scopePart is not null ? $"{scopePart}:{sessionAgent}" : sessionAgent;
        }

        return scopePart ?? "global";
    }

    private static bool HasToolLoopMessages(IEnumerable<ChatMessage> messages)
    {
        foreach (var msg in messages)
        {
            if (msg.Role == ChatRole.Tool)
            {
                return true;
            }

            if (msg.Contents is not null)
            {
                foreach (var content in msg.Contents)
                {
                    if (content is FunctionCallContent or FunctionResultContent)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private string ComputeMessageHash(IEnumerable<ChatMessage> messages)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var msg in messages)
        {
            AppendUtf8(hasher, msg.Role.Value);
            AppendUtf8(hasher, ":");
            AppendUtf8(hasher, msg.AuthorName);
            AppendUtf8(hasher, ":");
            AppendUtf8(hasher, msg.Text);
            AppendUtf8(hasher, ";");

            if (msg.Contents != null)
            {
                foreach (var content in msg.Contents)
                {
                    switch (content)
                    {
                        case TextReasoningContent trc:
                            AppendUtf8(hasher, "reasoning:");
                            AppendUtf8(hasher, trc.Text);
                            AppendUtf8(hasher, ";");
                            break;
                        case DataContent dc:
                            AppendUtf8(hasher, "data:");
                            AppendUtf8(hasher, dc.MediaType);
                            AppendUtf8(hasher, ":");
                            hasher.AppendData(dc.Data.Span);
                            AppendUtf8(hasher, ";");
                            break;
                        case UriContent uc:
                            AppendUtf8(hasher, "uri:");
                            AppendUtf8(hasher, uc.MediaType);
                            AppendUtf8(hasher, ":");
                            AppendUtf8(hasher, uc.Uri.ToString());
                            AppendUtf8(hasher, ";");
                            break;
                        case FunctionCallContent fcc:
                            AppendUtf8(hasher, "call:");
                            AppendUtf8(hasher, fcc.CallId);
                            AppendUtf8(hasher, ":");
                            AppendUtf8(hasher, fcc.Name);
                            AppendUtf8(hasher, ":");
                            if (fcc.Arguments != null)
                            {
                                foreach (var (k, v) in fcc.Arguments.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                                {
                                    AppendUtf8(hasher, k);
                                    AppendUtf8(hasher, "=");
                                    AppendUtf8(hasher, v is null ? null : _serializer.Serialize(v));
                                    AppendUtf8(hasher, "&");
                                }
                            }
                            AppendUtf8(hasher, ";");
                            break;
                        case FunctionResultContent frc:
                            AppendUtf8(hasher, "res:");
                            AppendUtf8(hasher, frc.CallId);
                            AppendUtf8(hasher, ":");
                            AppendUtf8(hasher, frc.Result?.ToString());
                            AppendUtf8(hasher, ":");
                            AppendUtf8(hasher, frc.Exception?.Message);
                            AppendUtf8(hasher, ";");
                            break;
                    }
                }
            }

            AppendUtf8(hasher, "|");
        }

        return Convert.ToHexString(hasher.GetHashAndReset());
    }

    private static void AppendUtf8(IncrementalHash hasher, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            hasher.AppendData(Encoding.UTF8.GetBytes(text));
        }
    }

    private sealed record ChatResponseDto
    {
        public List<ChatMessageDto> Messages { get; init; } = [];
        public string? ResponseId { get; init; }
        public string? ModelId { get; init; }
        public DateTimeOffset? CreatedAt { get; init; }
        public string? FinishReason { get; init; }
        public UsageDetailsDto? Usage { get; init; }

        public static ChatResponseDto FromChatResponse(ChatResponse response)
        {
            return new ChatResponseDto
            {
                Messages = response.Messages?.Select(ChatMessageDto.FromChatMessage).ToList() ?? [],
                ResponseId = response.ResponseId,
                ModelId = response.ModelId,
                CreatedAt = response.CreatedAt,
                FinishReason = response.FinishReason?.Value,
                Usage = response.Usage is not null ? UsageDetailsDto.FromUsageDetails(response.Usage) : null
            };
        }

        public ChatResponse ToChatResponse()
        {
            var msgs = Messages.Select(m => m.ToChatMessage()).ToList();
            var resp = new ChatResponse(msgs)
            {
                ResponseId = ResponseId,
                ModelId = ModelId,
                CreatedAt = CreatedAt,
                FinishReason = FinishReason is not null ? new ChatFinishReason(FinishReason) : null,
                Usage = Usage?.ToUsageDetails()
            };
            return resp;
        }
    }

    private sealed record ChatMessageDto
    {
        public string Role { get; init; } = "assistant";
        public string? Text { get; init; }
        public string? AuthorName { get; init; }
        public List<AIContentDto>? Contents { get; init; }

        public static ChatMessageDto FromChatMessage(ChatMessage msg)
        {
            var contentDtos = new List<AIContentDto>();
            if (msg.Contents is not null)
            {
                foreach (var c in msg.Contents)
                {
                    switch (c)
                    {
                        case TextReasoningContent trc:
                            contentDtos.Add(new AIContentDto
                            {
                                Kind = "reasoning",
                                Text = trc.Text
                            });
                            break;

                        case TextContent tc:
                            contentDtos.Add(new AIContentDto
                            {
                                Kind = "text",
                                Text = tc.Text
                            });
                            break;

                        case FunctionCallContent fcc:
                            contentDtos.Add(new AIContentDto
                            {
                                Kind = "functionCall",
                                CallId = fcc.CallId,
                                Name = fcc.Name,
                                Arguments = fcc.Arguments is not null
                                    ? new Dictionary<string, object?>(fcc.Arguments)
                                    : null
                            });
                            break;

                        case FunctionResultContent frc:
                            contentDtos.Add(new AIContentDto
                            {
                                Kind = "functionResult",
                                CallId = frc.CallId,
                                Result = frc.Result?.ToString(),
                                ErrorMessage = frc.Exception?.Message
                            });
                            break;

                        case DataContent dc:
                            contentDtos.Add(new AIContentDto
                            {
                                Kind = "data",
                                MediaType = dc.MediaType,
                                Base64Data = Convert.ToBase64String(dc.Data.ToArray())
                            });
                            break;

                        case UriContent uc:
                            contentDtos.Add(new AIContentDto
                            {
                                Kind = "uri",
                                MediaType = uc.MediaType,
                                UriString = uc.Uri?.ToString()
                            });
                            break;
                    }
                }
            }

            return new ChatMessageDto
            {
                Role = msg.Role.Value,
                Text = msg.Text,
                AuthorName = msg.AuthorName,
                Contents = contentDtos.Count > 0 ? contentDtos : null
            };
        }

        public ChatMessage ToChatMessage()
        {
            var role = new ChatRole(Role);
            if (Contents is null || Contents.Count == 0)
            {
                return new ChatMessage(role, Text ?? string.Empty)
                {
                    AuthorName = AuthorName
                };
            }

            var aiContents = new List<AIContent>();
            foreach (var dto in Contents)
            {
                switch (dto.Kind)
                {
                    case "reasoning":
                        aiContents.Add(new TextReasoningContent(dto.Text ?? string.Empty));
                        break;

                    case "text":
                        aiContents.Add(new TextContent(dto.Text ?? string.Empty));
                        break;

                    case "functionCall":
                        aiContents.Add(new FunctionCallContent(dto.CallId ?? string.Empty, dto.Name ?? string.Empty, dto.Arguments));
                        break;

                    case "functionResult":
                        var frc = new FunctionResultContent(dto.CallId ?? string.Empty, dto.Result);
                        if (!string.IsNullOrEmpty(dto.ErrorMessage))
                        {
                            frc.Exception = new InvalidOperationException(dto.ErrorMessage);
                        }

                        aiContents.Add(frc);
                        break;

                    case "data" when !string.IsNullOrEmpty(dto.Base64Data):
                        try
                        {
                            var bytes = Convert.FromBase64String(dto.Base64Data);
                            aiContents.Add(new DataContent(bytes, dto.MediaType ?? "application/octet-stream"));
                        }
                        catch
                        {
                            aiContents.Add(new TextContent($"[Data: {dto.MediaType}]"));
                        }
                        break;

                    case "uri" when !string.IsNullOrEmpty(dto.UriString) && Uri.TryCreate(dto.UriString, UriKind.Absolute, out var uri):
                        aiContents.Add(new UriContent(uri, dto.MediaType ?? "application/octet-stream"));
                        break;
                }
            }

            return new ChatMessage(role, aiContents)
            {
                AuthorName = AuthorName
            };
        }
    }

    private sealed record AIContentDto
    {
        public string Kind { get; init; } = "text";
        public string? Text { get; init; }
        public string? CallId { get; init; }
        public string? Name { get; init; }
        public Dictionary<string, object?>? Arguments { get; init; }
        public string? Result { get; init; }
        public string? ErrorMessage { get; init; }
        public string? MediaType { get; init; }
        public string? Base64Data { get; init; }
        public string? UriString { get; init; }
    }

    private sealed record UsageDetailsDto
    {
        public long? InputTokenCount { get; init; }
        public long? OutputTokenCount { get; init; }
        public long? TotalTokenCount { get; init; }
        public long? CachedInputTokenCount { get; init; }
        public long? ReasoningTokenCount { get; init; }

        public static UsageDetailsDto FromUsageDetails(UsageDetails usage)
        {
            return new UsageDetailsDto
            {
                InputTokenCount = usage.InputTokenCount,
                OutputTokenCount = usage.OutputTokenCount,
                TotalTokenCount = usage.TotalTokenCount,
                CachedInputTokenCount = usage.CachedInputTokenCount,
                ReasoningTokenCount = usage.ReasoningTokenCount
            };
        }

        public UsageDetails ToUsageDetails()
        {
            return new UsageDetails
            {
                InputTokenCount = InputTokenCount,
                OutputTokenCount = OutputTokenCount,
                TotalTokenCount = TotalTokenCount,
                CachedInputTokenCount = CachedInputTokenCount,
                ReasoningTokenCount = ReasoningTokenCount
            };
        }
    }
}
