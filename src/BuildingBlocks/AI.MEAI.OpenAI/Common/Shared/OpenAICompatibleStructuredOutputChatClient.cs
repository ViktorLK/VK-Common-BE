using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Sanitizes JSON schemas for OpenAI-compatible endpoints without forcing strict-mode
/// all-required/additionalProperties rewrites that non-OpenAI gateways reject.
/// </summary>
internal sealed class OpenAICompatibleStructuredOutputChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
{
    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => base.GetResponseAsync(messages, PrepareCompatibleOptions(options), cancellationToken);

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => base.GetStreamingResponseAsync(messages, PrepareCompatibleOptions(options), cancellationToken);

    private static ChatOptions? PrepareCompatibleOptions(ChatOptions? options)
    {
        if (options?.ResponseFormat is not ChatResponseFormatJson { Schema: { } schemaElement } jsonFormat)
        {
            return options;
        }

        var sanitizedJson = OpenAISchemaSanitizer.SanitizeCompatible(schemaElement.GetRawText());
        var schemaName = NormalizeSchemaName(jsonFormat.SchemaName);
        var schemaDescription = jsonFormat.SchemaDescription;

        var cloned = options.Clone();
        var existingFactory = cloned.RawRepresentationFactory;

        // Prevent Microsoft.Extensions.AI.OpenAI from rewriting optional properties into required without nullable types.
        cloned.ResponseFormat = null;
        cloned.RawRepresentationFactory = client =>
        {
            var completionOptions = existingFactory?.Invoke(client) as global::OpenAI.Chat.ChatCompletionOptions
                ?? new global::OpenAI.Chat.ChatCompletionOptions();
            completionOptions.ResponseFormat = global::OpenAI.Chat.ChatResponseFormat.CreateJsonSchemaFormat(
                jsonSchemaFormatName: schemaName,
                jsonSchema: BinaryData.FromString(sanitizedJson),
                jsonSchemaFormatDescription: schemaDescription,
                jsonSchemaIsStrict: false);
            return completionOptions;
        };

        return cloned;
    }

    private static string NormalizeSchemaName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return "structured_output";
        }

        var sb = new StringBuilder(Math.Min(rawName.Length, 64));
        foreach (char c in rawName)
        {
            if (sb.Length >= 64)
            {
                break;
            }

            sb.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        }

        return sb.Length > 0 ? sb.ToString() : "structured_output";
    }
}
