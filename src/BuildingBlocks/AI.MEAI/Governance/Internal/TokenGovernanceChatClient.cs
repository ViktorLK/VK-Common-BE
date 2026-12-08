using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using VK.Blocks.AI.MEAI.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Governance.Internal;

/// <summary>
/// Intercepts chat messages, enforces hard single-request token caps (OWN-REQUEST-CAP),
/// and propagates estimated input token counts into <c>vk.estimatedTokens</c>.
/// Preserves non-text AIContent (DataContent/UriContent/FunctionCallContent/FunctionResultContent).
/// Adheres to ARCH-12, CS.01, CS.03, AP.01, and MEA-04.
/// </summary>
// [ARCH-12] [AP.01] [CS.01] [CS.03] [MEA-04]
internal sealed class TokenGovernanceChatClient(
    IChatClient innerClient,
    IVKTokenCounter? tokenCounter,
    int maxContextTokens = 8192,
    ILogger? logger = null) : DelegatingChatClient(VKGuard.NotNull(innerClient))
{
    private const string EstimatedTokensProperty = "vk.estimatedTokens";

    private readonly IVKTokenCounter? _tokenCounter = tokenCounter;
    private readonly int _maxContextTokens = maxContextTokens;
    private readonly ILogger? _logger = logger;

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(messages);
        cancellationToken.ThrowIfCancellationRequested();

        var (validatedMessages, estimatedTokens) = EnforceRequestCap(messages, options);
        var effectiveOptions = WithEstimatedTokens(options, estimatedTokens);
        return base.GetResponseAsync(validatedMessages, effectiveOptions, cancellationToken);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(messages);
        cancellationToken.ThrowIfCancellationRequested();

        var (validatedMessages, estimatedTokens) = EnforceRequestCap(messages, options);
        var effectiveOptions = WithEstimatedTokens(options, estimatedTokens);

        await foreach (var update in base.GetStreamingResponseAsync(validatedMessages, effectiveOptions, cancellationToken).ConfigureAwait(false))
        {
            yield return update;
        }
    }

    // [CS.01] [MEA-04] Enforce hard request cap without silent pruning or truncation.
    private (IReadOnlyList<ChatMessage> Messages, int EstimatedTokens) EnforceRequestCap(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options)
    {
        var messageList = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();
        var totalTokens = EstimateTotalTokens(messageList, options);

        if (totalTokens > _maxContextTokens)
        {
            _logger?.TokenRequestCapExceeded(totalTokens, _maxContextTokens, Activity.Current?.TraceId.ToString());
            throw new AISecurityException(VKAIErrors.TokenBudgetExceeded, 1.0f);
        }

        return (messageList, totalTokens);
    }

    private ChatOptions WithEstimatedTokens(ChatOptions? options, int estimatedTokens)
    {
        var effectiveOptions = options?.Clone() ?? new ChatOptions();
        var additionalProperties = options?.AdditionalProperties is not null
            ? new AdditionalPropertiesDictionary(options.AdditionalProperties)
            : new AdditionalPropertiesDictionary();

        if (_tokenCounter is not null || !additionalProperties.ContainsKey(EstimatedTokensProperty))
        {
            additionalProperties[EstimatedTokensProperty] = estimatedTokens;
        }

        effectiveOptions.AdditionalProperties = additionalProperties;
        return effectiveOptions;
    }

    private int EstimateTotalTokens(IReadOnlyList<ChatMessage> messages, ChatOptions? options)
    {
        if (_tokenCounter is null)
        {
            return 0;
        }

        var modelId = options?.ModelId;
        var total = 0;

        if (!string.IsNullOrEmpty(options?.Instructions))
        {
            total += _tokenCounter.CountTokens(options.Instructions, modelId) + 4;
        }

        if (options?.Tools is { Count: > 0 })
        {
            foreach (var tool in options.Tools)
            {
                total += _tokenCounter.CountTokens(tool.Name, modelId);
                if (!string.IsNullOrEmpty(tool.Description))
                {
                    total += _tokenCounter.CountTokens(tool.Description, modelId);
                }

                if (tool is AIFunction af)
                {
                    total += _tokenCounter.CountTokens(af.JsonSchema.GetRawText(), modelId);
                }

                total += 8;
            }
        }

        foreach (var msg in messages)
        {
            if (!string.IsNullOrEmpty(msg.Text))
            {
                total += _tokenCounter.CountTokens(msg.Text, modelId);
            }

            if (msg.Contents is not null)
            {
                foreach (var content in msg.Contents)
                {
                    switch (content)
                    {
                        case TextReasoningContent trc when !string.IsNullOrEmpty(trc.Text):
                            total += _tokenCounter.CountTokens(trc.Text, modelId);
                            break;
                        case DataContent or UriContent:
                            total += 85; // Standard multi-modal tile estimate
                            break;
                        case FunctionCallContent fcc:
                            total += _tokenCounter.CountTokens(fcc.Name, modelId) + 16;
                            if (fcc.Arguments is not null)
                            {
                                foreach (var (k, v) in fcc.Arguments)
                                {
                                    total += _tokenCounter.CountTokens(k, modelId);
                                    if (v is not null)
                                    {
                                        total += _tokenCounter.CountTokens(v.ToString() ?? string.Empty, modelId);
                                    }
                                }
                            }
                            break;
                        case FunctionResultContent frc:
                            var resultStr = frc.Result?.ToString() ?? string.Empty;
                            total += _tokenCounter.CountTokens(resultStr, modelId) + 8;
                            break;
                    }
                }
            }

            total += 4; // Message boundary framing overhead
        }

        return total;
    }
}
