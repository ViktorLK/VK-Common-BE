using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Governance.Internal;

/// <summary>
/// Intercepts chat messages and masks PII before invoking the underlying LLM client.
/// Preserves non-text AIContent (DataContent/UriContent/FunctionCallContent/FunctionResultContent).
/// Adheres to ARCH-12, CS.01, CS.03, and AP.01.
/// </summary>
internal sealed class PrivacyChatClient(IChatClient innerClient, IVKPrivacyFilter privacyFilter)
    : DelegatingChatClient(innerClient)
{
    private readonly IVKPrivacyFilter _privacyFilter = VKGuard.NotNull(privacyFilter);

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var sanitized = await SanitizeMessagesAsync(messages, cancellationToken).ConfigureAwait(false);
        var sanitizedOptions = await SanitizeOptionsAsync(options, cancellationToken).ConfigureAwait(false);
        return await base.GetResponseAsync(sanitized, sanitizedOptions, cancellationToken).ConfigureAwait(false);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var sanitized = await SanitizeMessagesAsync(messages, cancellationToken).ConfigureAwait(false);
        var sanitizedOptions = await SanitizeOptionsAsync(options, cancellationToken).ConfigureAwait(false);
        await foreach (var update in base.GetStreamingResponseAsync(sanitized, sanitizedOptions, cancellationToken).ConfigureAwait(false))
        {
            yield return update;
        }
    }

    private async Task<ChatOptions?> SanitizeOptionsAsync(ChatOptions? options, CancellationToken ct)
    {
        if (options is null || string.IsNullOrWhiteSpace(options.Instructions))
        {
            return options;
        }

        var masked = await MaskFailClosedAsync(options.Instructions, ct).ConfigureAwait(false);
        if (masked == options.Instructions)
        {
            return options;
        }

        var cloned = options.Clone();
        cloned.Instructions = masked;
        return cloned;
    }

    private async Task<List<ChatMessage>> SanitizeMessagesAsync(IEnumerable<ChatMessage> messages, CancellationToken ct)
    {
        var list = new List<ChatMessage>();
        foreach (var msg in messages)
        {
            ct.ThrowIfCancellationRequested();

            if (msg.Contents is null || msg.Contents.Count == 0)
            {
                list.Add(msg);
                continue;
            }

            var newContents = new List<AIContent>(msg.Contents.Count);
            var modified = false;

            foreach (var content in msg.Contents)
            {
                if (content is TextContent tc && !string.IsNullOrWhiteSpace(tc.Text))
                {
                    var maskedText = await MaskFailClosedAsync(tc.Text, ct).ConfigureAwait(false);
                    if (maskedText != tc.Text)
                    {
                        newContents.Add(new TextContent(maskedText)
                        {
                            RawRepresentation = null,
                            AdditionalProperties = tc.AdditionalProperties is not null
                                ? new AdditionalPropertiesDictionary(tc.AdditionalProperties)
                                : null
                        });
                        modified = true;
                        continue;
                    }
                }
                else if (content is FunctionResultContent frc &&
                         frc.Result is string resultText &&
                         !string.IsNullOrWhiteSpace(resultText))
                {
                    var maskedResult = await MaskFailClosedAsync(resultText, ct).ConfigureAwait(false);
                    if (maskedResult != resultText)
                    {
                        newContents.Add(new FunctionResultContent(frc.CallId, maskedResult)
                        {
                            Exception = frc.Exception,
                            RawRepresentation = null,
                            AdditionalProperties = frc.AdditionalProperties is not null
                                ? new AdditionalPropertiesDictionary(frc.AdditionalProperties)
                                : null
                        });
                        modified = true;
                        continue;
                    }
                }

                // Preserve non-text AIContent (DataContent, UriContent, FunctionCallContent, FunctionResultContent, etc.)
                newContents.Add(content);
            }

            if (modified)
            {
                var updated = new ChatMessage(msg.Role, newContents)
                {
                    AuthorName = msg.AuthorName,
                    RawRepresentation = null,
                    MessageId = msg.MessageId,
                    CreatedAt = msg.CreatedAt,
                    AdditionalProperties = msg.AdditionalProperties is not null
                        ? new AdditionalPropertiesDictionary(msg.AdditionalProperties)
                        : null
                };
                list.Add(updated);
            }
            else
            {
                list.Add(msg);
            }
        }
        return list;
    }

    private async Task<string> MaskFailClosedAsync(string text, CancellationToken ct)
    {
        var maskRes = await _privacyFilter.MaskAsync(text, ct).ConfigureAwait(false);
        if (maskRes.IsFailure || maskRes.Value is null)
        {
            var error = maskRes.IsFailure
                ? maskRes.FirstError
                : VKAIErrors.SafetyViolation("Privacy filter returned an empty result.");
            throw new AISecurityException(error, 1.0f);
        }

        return maskRes.Value.MaskedText;
    }
}
