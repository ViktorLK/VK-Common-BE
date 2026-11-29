#pragma warning disable MEAI001

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.AI.MEAI.Embeddings.Internal;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Common.Shared;

/// <summary>
/// Factory for building MEAI IChatClient, IEmbeddingGenerator, and related AI clients from typed options
/// wrapped with a deterministic pipeline of DelegatingChatClient middlewares.
/// Adheres to ARCH-02, ARCH-05, OR.03, MEA-02, and MEA-03.
/// </summary>
internal static class AIMEAIClientFactory
{
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The underlying IChatClient lifecycle is managed by ChatClientBuilder and the dependency injection container.")]
    public static IChatClient CreateChatClient(
        VKAIMEAIProviderSettings providerSettings,
        VKAIMEAIClientChainSettings chainSettings,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(providerSettings);
        VKGuard.NotNull(chainSettings);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, providerSettings.Provider);

        var adapter = ResolveAdapter(serviceProvider, providerSettings.Provider);
        var baseClient = adapter.CreateChatClient(providerSettings, httpClient);

        // Wrap with pipeline middlewares adhering to deterministic order (ARCH-05, MEA-03, SYN-05)
        // Outer-to-inner order in ChatClientBuilder:
        // 1. OpenTelemetry & Audit logging (outermost: records logical call telemetry and audit)
        // 2. Idempotency & Caching (caches logical-call requests; bypasses tool invocation and routing on hit)
        // 3. Function invocation (executes tools on cache miss unless an upstream runtime already owns tool invocation)
        // 4. OutboundGuard & RequestCap (Prompt injection, Privacy PII masking, Token governance & hard request cap)
        // 5. Routing / Failover (resolves candidates, performs bounded failover per concrete LLM round)
        // 6. Per-Connection Transport (baseClient)
        var builder = new ChatClientBuilder(baseClient);

        // 1. OpenTelemetry & Audit
        if (chainSettings.EnableOpenTelemetry)
        {
            builder.UseOpenTelemetry(sourceName: VKAIMEAIDiagnosticsConstants.ServiceName, configure: t =>
            {
                t.EnableSensitiveData = false;
            });
        }

        if (chainSettings.EnableAudit)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
            builder.Use(inner => new AuditChatClient(inner, logger, timeProvider));
        }

        // 2. Idempotency & Caching
        if (chainSettings.EnableCaching)
        {
            var cache = serviceProvider.GetRequiredService<IVKAICache>();
            var serializer = serviceProvider.GetRequiredService<IVKJsonSerializer>();
            builder.Use(inner => new IdempotencyChatClient(inner, cache, serializer));
        }

        // 3. Function invocation (single ownership gate per MEA-01 / MEA-03)
        if (chainSettings.EnableFunctionInvocation)
        {
            builder.Use(inner =>
            {
                var invoking = new ChatClientBuilder(inner).UseFunctionInvocation().Build();
                return new FunctionInvocationGateChatClient(inner, invoking);
            });
        }

        // 4. OutboundGuard & RequestCap (Prompt injection, Privacy, Token governance)
        if (chainSettings.EnableInjectionGuard)
        {
            var injectionDetector = serviceProvider.GetRequiredService<IVKInjectionDetector>();
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            builder.Use(inner => new PromptInjectionChatClient(inner, injectionDetector, logger));
        }

        if (chainSettings.EnablePrivacy)
        {
            var privacyFilter = serviceProvider.GetRequiredService<IVKPrivacyFilter>();
            builder.Use(inner => new PrivacyChatClient(inner, privacyFilter));
        }

        if (chainSettings.EnableTokenGovernance)
        {
            var tokenCounter = serviceProvider.GetService<IVKTokenCounter>();
            if (tokenCounter is not null)
            {
                var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
                // [MEA-04] Hard request cap only; context pruning belongs to AI.Psyche and AI.AgentFramework.
                builder.Use(inner => new TokenGovernanceChatClient(
                    inner,
                    tokenCounter,
                    chainSettings.MaxContextTokens,
                    logger));
            }
        }

        // 5. Routing / Failover (optional: wired when Synapse routing or invocation observation is registered)
        // [SYN-03] In Gateway cost-only mode (routingPolicy is NoOp or absent while !invocationObserver.IsNoOp),
        // AIFailoverChatClient must still be wired so OnRoutingUpdateAsync reports ScopeKey and CorrelationTags.
        var routingPolicy = serviceProvider.GetService<IVKAIRoutingPolicy>();
        var invocationObserver = serviceProvider.GetService<IVKAIInvocationObserver>();
        var guidGenerator = serviceProvider.GetService<IVKGuidGenerator>();
        var routingTimeProvider = serviceProvider.GetService<TimeProvider>();
        var hasRoutingOrObserver =
            (routingPolicy is not null && invocationObserver is not null) ||
            (routingPolicy is not null && !routingPolicy.IsNoOp) ||
            (invocationObserver is not null && !invocationObserver.IsNoOp);

        if (hasRoutingOrObserver && guidGenerator is not null)
        {
            var effectiveRoutingPolicy = routingPolicy ?? NoOpGatewayRoutingPolicy.Instance;
            var effectiveObserver = invocationObserver ?? NoOpGatewayInvocationObserver.Instance;
            var meaiOptions = serviceProvider.GetService<IOptions<VKAIMEAIOptions>>()?.Value;
            var maxTotalAttempts = Math.Max(1, meaiOptions?.TransportResilience.MaxTotalAttempts ?? 4);
            var candidateClients = new ConcurrentDictionary<string, IChatClient>(StringComparer.OrdinalIgnoreCase);
            var transientClients = new ConcurrentQueue<IChatClient>();
            var providerAdapters = serviceProvider.GetServices<IVKMEAIProviderAdapter>().ToArray();

            builder.Use(inner => new AIFailoverChatClient(
                inner,
                effectiveRoutingPolicy,
                effectiveObserver,
                guidGenerator,
                routingTimeProvider,
                candidateClientResolver: null,
                maxTotalAttempts,
                onDispose: () => DisposeCandidateClients(candidateClients, transientClients, inner),
                providerAdapters: providerAdapters,
                asyncCandidateClientResolver: (candidate, scopeKey, ct) => ResolveCandidateChatClientAsync(
                    candidate,
                    scopeKey,
                    inner,
                    providerSettings,
                    meaiOptions,
                    candidateClients,
                    transientClients,
                    httpFactory,
                    serviceProvider,
                    ct)));
        }

        return builder.Build();
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The underlying IEmbeddingGenerator lifecycle is managed by the dependency injection container.")]
    public static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        VKAIMEAIProviderSettings providerSettings,
        VKAIMEAIClientChainSettings chainSettings,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(providerSettings);
        VKGuard.NotNull(chainSettings);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, providerSettings.Provider);

        var adapter = ResolveAdapter(serviceProvider, providerSettings.Provider);
        var baseGenerator = adapter.CreateEmbeddingGenerator(providerSettings, httpClient);

        // Wrap with pipeline middlewares adhering to deterministic order (ARCH-05, ADR-021)
        var builder = baseGenerator.AsBuilder();

        if (chainSettings.EnablePrivacy)
        {
            var privacyFilter = serviceProvider.GetRequiredService<IVKPrivacyFilter>();
            builder.Use(inner => new PrivacyEmbeddingGenerator(inner, privacyFilter));
        }

        if (chainSettings.EnableOpenTelemetry)
        {
            builder.UseOpenTelemetry(sourceName: VKAIMEAIDiagnosticsConstants.ServiceName);
        }

        if (chainSettings.EnableAudit)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
            builder.Use(inner => new AuditEmbeddingGenerator(inner, logger, timeProvider));
        }

        return builder.Build();
    }

    public static ITextToSpeechClient CreateTextToSpeechClient(
        VKAIMEAIProviderSettings options,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, options.Provider);
        var adapter = ResolveAdapter(serviceProvider, options.Provider);

        return adapter.CreateTextToSpeechClient(options, httpClient);
    }

    public static ISpeechToTextClient CreateSpeechToTextClient(
        VKAIMEAIProviderSettings options,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, options.Provider);
        var adapter = ResolveAdapter(serviceProvider, options.Provider);

        return adapter.CreateSpeechToTextClient(options, httpClient);
    }

    public static IImageGenerator CreateImageGenerator(
        VKAIMEAIProviderSettings options,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, options.Provider);
        var adapter = ResolveAdapter(serviceProvider, options.Provider);

        return adapter.CreateImageGenerator(options, httpClient);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Resolved candidate IChatClient instances are tracked and disposed with the AIFailoverChatClient pipeline.")]
    private static async ValueTask<IChatClient?> ResolveCandidateChatClientAsync(
        VKAIRouteCandidate candidate,
        VKAIScopeKey? scopeKey,
        IChatClient innerClient,
        VKAIMEAIProviderSettings currentProviderSettings,
        VKAIMEAIOptions? meaiOptions,
        ConcurrentDictionary<string, IChatClient> candidateClients,
        ConcurrentQueue<IChatClient> transientClients,
        IHttpClientFactory httpFactory,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        string? matchedKey = null;
        VKAIMEAIProviderSettings? targetSettings = null;

        if (meaiOptions is not null &&
            meaiOptions.ProviderSettings.Count > 0 &&
            TryResolveCandidateProviderSettings(candidate, meaiOptions, out var resolvedKey, out var resolvedSettings))
        {
            matchedKey = resolvedKey;
            targetSettings = resolvedSettings;
        }
        else if (Enum.TryParse<VKAIProviderType>(candidate.Provider, ignoreCase: true, out var parsedProvider) &&
                 (!string.IsNullOrWhiteSpace(candidate.CredentialRef) || candidate.Endpoint is not null))
        {
            matchedKey = candidate.ConnectionId;
            targetSettings = new VKAIMEAIProviderSettings { Provider = parsedProvider };
        }
        else
        {
            return innerClient;
        }

        // [MEA-02] Resolve dynamic CredentialRef secrets on demand without caching plaintext in enumerable state.
        VKSensitiveString? resolvedApiKey = null;
        var hasCredentialRef = !string.IsNullOrWhiteSpace(candidate.CredentialRef);
        if (hasCredentialRef)
        {
            var credentialResolver = serviceProvider.GetService<IVKAICredentialResolver>();
            if (credentialResolver is null)
            {
                throw new AISecurityException(VKAIErrors.AuthenticationFailed, 1.0f);
            }

            var effectiveScopeKey = scopeKey ?? new VKAIScopeKey(
                !string.IsNullOrWhiteSpace(candidate.ConnectionId) ? candidate.ConnectionId : "default");
            var credentialResult = await credentialResolver
                .ResolveAsync(effectiveScopeKey, candidate.CredentialRef!, cancellationToken)
                .ConfigureAwait(false);
            if (credentialResult.IsFailure)
            {
                throw new AISecurityException(credentialResult.FirstError, 1.0f);
            }

            resolvedApiKey = credentialResult.Value;
        }

        var candidateModel = !string.IsNullOrWhiteSpace(candidate.DeploymentName)
            ? candidate.DeploymentName
            : candidate.ModelId;
        var hasCustomCandidateModel = string.IsNullOrWhiteSpace(targetSettings.ChatModelId) && !string.IsNullOrWhiteSpace(candidateModel);
        var candidateEndpoint = candidate.Endpoint?.ToString();
        var effectiveSettings = targetSettings with
        {
            ApiKey = resolvedApiKey ?? targetSettings.ApiKey,
            Endpoint = !string.IsNullOrWhiteSpace(candidateEndpoint) ? candidateEndpoint : targetSettings.Endpoint,
            ChatModelId = hasCustomCandidateModel ? candidateModel : targetSettings.ChatModelId
        };

        if (IsSameProviderSettings(effectiveSettings, currentProviderSettings))
        {
            return innerClient;
        }

        if (hasCredentialRef)
        {
            var dynamicHttpClient = ResolveHttpClient(httpFactory, effectiveSettings.Provider);
            var dynamicAdapter = ResolveAdapter(serviceProvider, effectiveSettings.Provider);
            var dynamicClient = dynamicAdapter.CreateChatClient(effectiveSettings, dynamicHttpClient);
            transientClients.Enqueue(dynamicClient);
            return dynamicClient;
        }

        var cacheKey = hasCustomCandidateModel ? $"{matchedKey}:{candidateModel}" : matchedKey;
        if (!string.IsNullOrWhiteSpace(candidateEndpoint))
        {
            cacheKey = $"{cacheKey}:{candidateEndpoint}";
        }

        return candidateClients.GetOrAdd(cacheKey, _ =>
        {
            var candidateHttpClient = ResolveHttpClient(httpFactory, effectiveSettings.Provider);
            var candidateAdapter = ResolveAdapter(serviceProvider, effectiveSettings.Provider);
            return candidateAdapter.CreateChatClient(effectiveSettings, candidateHttpClient);
        });
    }

    private static bool TryResolveCandidateProviderSettings(
        VKAIRouteCandidate candidate,
        VKAIMEAIOptions meaiOptions,
        [NotNullWhen(true)] out string? matchedKey,
        [NotNullWhen(true)] out VKAIMEAIProviderSettings? matchedSettings)
    {
        if (!string.IsNullOrWhiteSpace(candidate.ConnectionId) &&
            meaiOptions.ProviderSettings.TryGetValue(candidate.ConnectionId, out var byConnectionId))
        {
            matchedKey = candidate.ConnectionId;
            matchedSettings = byConnectionId;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(candidate.Provider))
        {
            if (meaiOptions.ProviderSettings.TryGetValue(candidate.Provider, out var byProviderKey))
            {
                matchedKey = candidate.Provider;
                matchedSettings = byProviderKey;
                return true;
            }

            if (Enum.TryParse<VKAIProviderType>(candidate.Provider, ignoreCase: true, out var providerType))
            {
                foreach (var (key, settings) in meaiOptions.ProviderSettings)
                {
                    if (settings.Provider == providerType)
                    {
                        matchedKey = key;
                        matchedSettings = settings;
                        return true;
                    }
                }
            }
        }

        matchedKey = null;
        matchedSettings = null;
        return false;
    }

    private static bool IsSameProviderSettings(VKAIMEAIProviderSettings left, VKAIMEAIProviderSettings right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        return left.Provider == right.Provider &&
               string.Equals(left.Endpoint, right.Endpoint, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(left.ApiKey?.Reveal(), right.ApiKey?.Reveal(), StringComparison.Ordinal) &&
               string.Equals(left.OrganizationId, right.OrganizationId, StringComparison.Ordinal) &&
               string.Equals(left.ProjectId, right.ProjectId, StringComparison.Ordinal) &&
               string.Equals(left.ChatModelId, right.ChatModelId, StringComparison.OrdinalIgnoreCase) &&
               left.TimeoutSeconds == right.TimeoutSeconds;
    }

    private static HttpClient ResolveHttpClient(IHttpClientFactory httpFactory, VKAIProviderType provider)
        => httpFactory.CreateClient(VKAIMEAIDiagnosticsConstants.GetHttpClientName(provider))
           ?? httpFactory.CreateClient(VKAIMEAIDiagnosticsConstants.HttpClientName);

    // [MEA-02] Explicit adapter resolution without concrete/reflection fallback.
    private static IVKMEAIProviderAdapter ResolveAdapter(
        IServiceProvider serviceProvider,
        VKAIProviderType provider)
    {
        var registered = serviceProvider.GetServices<IVKMEAIProviderAdapter>();
        var match = registered.FirstOrDefault(a => a.Provider == provider);
        if (match is not null)
        {
            return match;
        }

        throw new NotSupportedException(
            $"Provider '{provider}' is not registered. Register an IVKMEAIProviderAdapter (e.g. AddOpenAI(), AddAzureOpenAI(), AddGoogle(), AddOllama()) on the AI.MEAI builder.");
    }

    private static void DisposeCandidateClients(
        ConcurrentDictionary<string, IChatClient> candidateClients,
        ConcurrentQueue<IChatClient> transientClients,
        IChatClient fallbackClient)
    {
        foreach (var (_, client) in candidateClients)
        {
            if (!ReferenceEquals(client, fallbackClient))
            {
                client.Dispose();
            }
        }

        candidateClients.Clear();

        while (transientClients.TryDequeue(out var transientClient))
        {
            if (!ReferenceEquals(transientClient, fallbackClient))
            {
                transientClient.Dispose();
            }
        }
    }

    /// <summary>
    /// Enforces single tool-invocation ownership per call chain (MEA-01):
    /// when an upstream runtime (e.g. AgentFramework) sets <c>vk.autoInvokeTools = false</c>,
    /// this gate bypasses the inner MEAI <see cref="FunctionInvokingChatClient"/>.
    /// </summary>
    private sealed class FunctionInvocationGateChatClient(
        IChatClient directInnerClient,
        IChatClient functionInvokingClient) : DelegatingChatClient(functionInvokingClient)
    {
        private readonly IChatClient _directInnerClient = VKGuard.NotNull(directInnerClient);
        private readonly IChatClient _functionInvokingClient = VKGuard.NotNull(functionInvokingClient);

        public override Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var target = SelectTarget(options);
            return target.GetResponseAsync(messages, options, cancellationToken);
        }

        public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var target = SelectTarget(options);
            return target.GetStreamingResponseAsync(messages, options, cancellationToken);
        }

        private IChatClient SelectTarget(ChatOptions? options)
        {
            if (options?.AdditionalProperties is not null)
            {
                if (options.AdditionalProperties.TryGetValue("vk.autoInvokeTools", out var autoInvoke) &&
                    autoInvoke is false)
                {
                    return _directInnerClient;
                }

                if (options.AdditionalProperties.TryGetValue("vk.maxAutoToolRounds", out var maxRoundsObj) &&
                    maxRoundsObj is int maxRounds &&
                    maxRounds > 0 &&
                    _functionInvokingClient is FunctionInvokingChatClient fic)
                {
                    fic.MaximumIterationsPerRequest = maxRounds;
                }
            }

            return _functionInvokingClient;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _functionInvokingClient.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class NoOpGatewayRoutingPolicy : IVKAIRoutingPolicy
    {
        private static readonly VKAIRouteDecision EmptyDecision = new()
        {
            Candidates = Array.Empty<VKAIRouteCandidate>(),
            MaxFailoverAttempts = 0,
            AllowCrossProviderFailover = false
        };

        public static NoOpGatewayRoutingPolicy Instance { get; } = new();

        public bool IsNoOp => true;

        public ValueTask<VKResult<VKAIRouteDecision>> DecideAsync(
            VKAIRouteRequest request,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(VKResult.Success(EmptyDecision));
    }

    private sealed class NoOpGatewayInvocationObserver : IVKAIInvocationObserver
    {
        public static NoOpGatewayInvocationObserver Instance { get; } = new();

        public bool IsNoOp => true;

        public ValueTask ReportAsync(
            VKAIInvocationOutcome outcome,
            CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }
}
