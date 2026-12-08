using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using OpenAI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Routes Azure OpenAI per-request <see cref="ChatOptions.ModelId"/> overrides to the corresponding
/// deployment-scoped <see cref="IChatClient"/> so URL deployment paths match request payloads.
/// </summary>
internal sealed class AzureDeploymentRoutingChatClient : DelegatingChatClient
{
    private const int MaxCachedClients = 64;

    private readonly OpenAIClient _rootClient;
    private readonly VKAIMEAIProviderSettings _providerSettings;
    private readonly string _defaultDeployment;
    private readonly ConcurrentDictionary<string, IChatClient> _clients = new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    public AzureDeploymentRoutingChatClient(
        OpenAIClient rootClient,
        VKAIMEAIProviderSettings providerSettings,
        string defaultDeployment,
        IChatClient defaultClient)
        : base(VKGuard.NotNull(defaultClient))
    {
        _rootClient = VKGuard.NotNull(rootClient);
        _providerSettings = VKGuard.NotNull(providerSettings);
        _defaultDeployment = VKGuard.NotNullOrWhiteSpace(defaultDeployment);
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (targetClient, isEphemeral) = ResolveClient(options);
        try
        {
            return await targetClient.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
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
            await foreach (var update in targetClient
                .GetStreamingResponseAsync(messages, options, cancellationToken)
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
        Justification = "Ownership of created IChatClient instances is stored in _clients or disposed by the caller when ephemeral.")]
    private (IChatClient Client, bool IsEphemeral) ResolveClient(ChatOptions? options)
    {
        if (string.IsNullOrWhiteSpace(options?.ModelId))
        {
            return (InnerClient, false);
        }

        var targetDeployment = _providerSettings.ResolveModelOrDeployment(options.ModelId) ?? options.ModelId;
        if (string.IsNullOrWhiteSpace(targetDeployment) ||
            string.Equals(targetDeployment, _defaultDeployment, StringComparison.OrdinalIgnoreCase))
        {
            return (InnerClient, false);
        }

        if (_clients.TryGetValue(targetDeployment, out var cached))
        {
            return (cached, false);
        }

        var created = _rootClient.GetChatClient(targetDeployment).AsIChatClient();
        if (_clients.Count < MaxCachedClients)
        {
            if (_clients.TryAdd(targetDeployment, created))
            {
                return (created, false);
            }

            created.Dispose();
            if (_clients.TryGetValue(targetDeployment, out var winner))
            {
                return (winner, false);
            }
        }

        return (created, true);
    }
}
