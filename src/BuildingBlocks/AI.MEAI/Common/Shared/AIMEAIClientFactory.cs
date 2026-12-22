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
using VK.Blocks.AI.MEAI.Audio.Internal;
using VK.Blocks.AI.MEAI.Chat.Internal;
using VK.Blocks.AI.MEAI.Embeddings.Internal;
using VK.Blocks.AI.MEAI.Governance.Internal;
using VK.Blocks.AI.MEAI.ImageGeneration.Internal;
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
        IServiceProvider serviceProvider,
        bool enableRoutingFailover = true)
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
            builder.UseOpenTelemetry(sourceName: VKAIMEAIBlock.Instance.ActivitySourceName, configure: t =>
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
            builder.Use(inner => new FunctionInvocationGateChatClient(inner));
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
            var tokenCounter = serviceProvider.GetRequiredService<IVKTokenCounter>();
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            // [MEA-04] Hard request cap only; context pruning belongs to AI.Psyche and AI.AgentFramework.
            builder.Use(inner => new TokenGovernanceChatClient(
                inner,
                tokenCounter,
                chainSettings.MaxContextTokens,
                logger));
        }

        // 5. Routing / Failover (optional: wired when Synapse routing or invocation observation is registered)
        // [SYN-03] In Gateway cost-only mode (routingPolicy is NoOp or absent while !invocationObserver.IsNoOp),
        // AIFailoverChatClient must still be wired so OnRoutingUpdateAsync reports ScopeKey and CorrelationTags.
        var routingPolicy = serviceProvider.GetService<IVKAIRoutingPolicy>();
        var invocationObserver = serviceProvider.GetService<IVKAIInvocationObserver>();
        var routingTimeProvider = serviceProvider.GetService<TimeProvider>();
        var requiresGovernance =
            (routingPolicy is not null && !routingPolicy.IsNoOp) ||
            (invocationObserver is not null && !invocationObserver.IsNoOp);
        var hasRoutingOrObserver =
            requiresGovernance ||
            (routingPolicy is not null && invocationObserver is not null);

        if (enableRoutingFailover && hasRoutingOrObserver)
        {
            // [CS.07] Fail fast when active routing or invocation observation is wired without IVKGuidGenerator.
            var guidGenerator = requiresGovernance
                ? serviceProvider.GetRequiredService<IVKGuidGenerator>()
                : serviceProvider.GetService<IVKGuidGenerator>();

            if (guidGenerator is not null)
            {
                var effectiveRoutingPolicy = routingPolicy ?? NoOpGatewayRoutingPolicy.Instance;
                var effectiveObserver = invocationObserver ?? NoOpGatewayInvocationObserver.Instance;
                var meaiOptions = serviceProvider.GetService<VKAIMEAIOptions>();
                var maxTotalAttempts = Math.Max(1, meaiOptions?.TransportResilience.MaxTotalAttempts ?? 4);
                var candidateClients = new BoundedLruCache<string, RefCountedClient>(
                    MaxCachedCandidateClients,
                    StringComparer.OrdinalIgnoreCase,
                    onEvict: static entry => entry.Release());
                var providerAdapters = serviceProvider.GetServices<IVKMEAIProviderAdapter>().ToArray();
                var schemaCache = serviceProvider.GetService<ResponseSchemaCache>();
                var failoverLogger = serviceProvider.GetService<ILoggerFactory>()?.CreateLogger(VKAIMEAIBlock.Instance.ActivitySourceName);

                builder.Use(inner => new AIFailoverChatClient(
                    inner,
                    effectiveRoutingPolicy,
                    effectiveObserver,
                    guidGenerator,
                    routingTimeProvider,
                    candidateClientResolver: null,
                    maxTotalAttempts,
                    onDispose: () => DisposeCandidateClients(candidateClients),
                    providerAdapters: providerAdapters,
                    asyncCandidateClientResolver: (candidate, scopeKey, ct) => ResolveCandidateChatClientAsync(
                        candidate,
                        scopeKey,
                        inner,
                        providerSettings,
                        meaiOptions,
                        candidateClients,
                        httpFactory,
                        serviceProvider,
                        ct),
                    schemaCache: schemaCache,
                    logger: failoverLogger));
            }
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

        // Wrap with pipeline middlewares adhering to deterministic order (ARCH-05, MEA-03)
        // Outer-to-inner order: OTel/Audit -> OutboundGuard -> Transport
        var builder = baseGenerator.AsBuilder();

        if (chainSettings.EnableOpenTelemetry)
        {
            builder.UseOpenTelemetry(sourceName: VKAIMEAIBlock.Instance.ActivitySourceName, configure: t =>
            {
                t.EnableSensitiveData = false;
            });
        }

        if (chainSettings.EnableAudit)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
            builder.Use(inner => new AuditEmbeddingGenerator(inner, logger, timeProvider));
        }

        if (chainSettings.EnablePrivacy)
        {
            var privacyFilter = serviceProvider.GetRequiredService<IVKPrivacyFilter>();
            builder.Use(inner => new PrivacyEmbeddingGenerator(inner, privacyFilter));
        }

        return builder.Build();
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The underlying ITextToSpeechClient lifecycle is managed by TextToSpeechClientBuilder and the dependency injection container.")]
    public static ITextToSpeechClient CreateTextToSpeechClient(
        VKAIMEAIProviderSettings options,
        VKAIMEAIClientChainSettings chainSettings,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(chainSettings);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, options.Provider);
        var adapter = ResolveAdapter(serviceProvider, options.Provider);
        var baseClient = adapter.CreateTextToSpeechClient(options, httpClient);

        var builder = baseClient.AsBuilder();

        if (chainSettings.EnableOpenTelemetry)
        {
            builder.UseOpenTelemetry(sourceName: VKAIMEAIBlock.Instance.ActivitySourceName, configure: t =>
            {
                t.EnableSensitiveData = false;
            });
        }

        if (chainSettings.EnableAudit)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
            builder.Use(inner => new AuditTextToSpeechClient(inner, logger, timeProvider));
        }

        if (chainSettings.EnablePrivacy)
        {
            var privacyFilter = serviceProvider.GetRequiredService<IVKPrivacyFilter>();
            builder.Use(inner => new PrivacyTextToSpeechClient(inner, privacyFilter));
        }

        return builder.Build();
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The underlying ISpeechToTextClient lifecycle is managed by SpeechToTextClientBuilder and the dependency injection container.")]
    public static ISpeechToTextClient CreateSpeechToTextClient(
        VKAIMEAIProviderSettings options,
        VKAIMEAIClientChainSettings chainSettings,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(chainSettings);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, options.Provider);
        var adapter = ResolveAdapter(serviceProvider, options.Provider);
        var baseClient = adapter.CreateSpeechToTextClient(options, httpClient);

        var builder = baseClient.AsBuilder();

        if (chainSettings.EnableOpenTelemetry)
        {
            builder.UseOpenTelemetry(sourceName: VKAIMEAIBlock.Instance.ActivitySourceName, configure: t =>
            {
                t.EnableSensitiveData = false;
            });
        }

        if (chainSettings.EnableAudit)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
            builder.Use(inner => new AuditSpeechToTextClient(inner, logger, timeProvider));
        }

        return builder.Build();
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the dynamically created IChatClient is transferred to the caller, which disposes it after use.")]
    internal static async ValueTask<(IChatClient Client, VKAIMEAIProviderSettings Settings)?> TryResolveDynamicChatClientAsync(
        VKAIProviderType? requestedProvider,
        string? requestedModelId,
        VKAIMEAIOptions? meaiOptions,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var settingsResolver = serviceProvider.GetService<IVKAIExecutionSettingsResolver>();
        if (settingsResolver is null)
        {
            return null;
        }

        var executionSettings = await settingsResolver
            .ResolveAsync(VKAICapability.Chat, requestedProvider, requestedModelId, cancellationToken)
            .ConfigureAwait(false);
        if (executionSettings is null)
        {
            return null;
        }

        var effectiveSettings = MapExecutionSettings(VKAICapability.Chat, executionSettings);

        var chainSettings = meaiOptions?.ChainSettings ?? new VKAIMEAIClientChainSettings();
        var client = CreateChatClient(effectiveSettings, chainSettings, serviceProvider, enableRoutingFailover: false);
        return (client, effectiveSettings);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the dynamically created IEmbeddingGenerator is transferred to the caller, which disposes it after use.")]
    internal static async ValueTask<(IEmbeddingGenerator<string, Embedding<float>> Generator, VKAIMEAIProviderSettings Settings)?> TryResolveDynamicEmbeddingGeneratorAsync(
        VKAIProviderType? requestedProvider,
        string? requestedModelId,
        VKAIMEAIOptions? meaiOptions,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var settingsResolver = serviceProvider.GetService<IVKAIExecutionSettingsResolver>();
        if (settingsResolver is null)
        {
            return null;
        }

        var executionSettings = await settingsResolver
            .ResolveAsync(VKAICapability.Embedding, requestedProvider, requestedModelId, cancellationToken)
            .ConfigureAwait(false);
        if (executionSettings is null)
        {
            return null;
        }

        var effectiveSettings = MapExecutionSettings(VKAICapability.Embedding, executionSettings);

        var chainSettings = meaiOptions?.ChainSettings ?? new VKAIMEAIClientChainSettings();
        var generator = CreateEmbeddingGenerator(effectiveSettings, chainSettings, serviceProvider);
        return (generator, effectiveSettings);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the dynamically created ITextToSpeechClient is transferred to the caller, which disposes it after use.")]
    internal static async ValueTask<(ITextToSpeechClient Client, VKAIProviderType Provider)?> TryResolveDynamicTextToSpeechClientAsync(
        VKAIProviderType? requestedProvider,
        VKAIMEAIOptions? meaiOptions,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        VKAIMEAIProviderSettings? effectiveSettings = null;
        var settingsResolver = serviceProvider.GetService<IVKAIExecutionSettingsResolver>();
        if (settingsResolver is not null)
        {
            var executionSettings = await settingsResolver
                .ResolveAsync(VKAICapability.Tts, requestedProvider, null, cancellationToken)
                .ConfigureAwait(false);
            if (executionSettings is not null)
            {
                effectiveSettings = MapExecutionSettings(VKAICapability.Tts, executionSettings);
            }
        }

        effectiveSettings ??= await TryResolveAudioCandidateSettingsAsync(
                requestedProvider,
                meaiOptions,
                serviceProvider,
                cancellationToken)
            .ConfigureAwait(false);
        if (effectiveSettings is null)
        {
            return null;
        }

        var chainSettings = meaiOptions?.ChainSettings ?? new VKAIMEAIClientChainSettings();
        var client = CreateTextToSpeechClient(effectiveSettings, chainSettings, serviceProvider);
        return (client, effectiveSettings.Provider);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the dynamically created ISpeechToTextClient is transferred to the caller, which disposes it after use.")]
    internal static async ValueTask<(ISpeechToTextClient Client, VKAIProviderType Provider)?> TryResolveDynamicSpeechToTextClientAsync(
        VKAIProviderType? requestedProvider,
        VKAIMEAIOptions? meaiOptions,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        VKAIMEAIProviderSettings? effectiveSettings = null;
        var settingsResolver = serviceProvider.GetService<IVKAIExecutionSettingsResolver>();
        if (settingsResolver is not null)
        {
            var executionSettings = await settingsResolver
                .ResolveAsync(VKAICapability.Stt, requestedProvider, null, cancellationToken)
                .ConfigureAwait(false);
            if (executionSettings is not null)
            {
                effectiveSettings = MapExecutionSettings(VKAICapability.Stt, executionSettings);
            }
        }

        effectiveSettings ??= await TryResolveAudioCandidateSettingsAsync(
                requestedProvider,
                meaiOptions,
                serviceProvider,
                cancellationToken)
            .ConfigureAwait(false);
        if (effectiveSettings is null)
        {
            return null;
        }

        var chainSettings = meaiOptions?.ChainSettings ?? new VKAIMEAIClientChainSettings();
        var client = CreateSpeechToTextClient(effectiveSettings, chainSettings, serviceProvider);
        return (client, effectiveSettings.Provider);
    }

    private static VKAIMEAIProviderSettings MapExecutionSettings(
        VKAICapability capability,
        VKAIExecutionSettings executionSettings) => new()
    {
        Provider = executionSettings.Provider,
        ApiKey = executionSettings.ApiKey,
        Endpoint = executionSettings.Endpoint,
        ChatModelId = capability == VKAICapability.Chat ? executionSettings.ModelId : null,
        TranscriptionModelId = capability == VKAICapability.Stt ? executionSettings.ModelId : null,
        SpeechModelId = capability == VKAICapability.Tts ? executionSettings.ModelId : null,
        EmbeddingModelId = capability == VKAICapability.Embedding ? executionSettings.ModelId : null,
        ImageModelId = capability == VKAICapability.Image ? executionSettings.ModelId : null
    };

    private static async ValueTask<VKAIMEAIProviderSettings?> TryResolveAudioCandidateSettingsAsync(
        VKAIProviderType? requestedProvider,
        VKAIMEAIOptions? meaiOptions,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var routingPolicy = serviceProvider.GetService<IVKAIRoutingPolicy>();
        if (routingPolicy is null || routingPolicy.IsNoOp)
        {
            return null;
        }

        var decisionResult = await routingPolicy
            .DecideAsync(new VKAIRouteRequest { Profile = "default" }, cancellationToken)
            .ConfigureAwait(false);
        if (decisionResult.IsFailure || decisionResult.Value.Candidates.Count == 0)
        {
            return null;
        }

        var registeredAdapters = serviceProvider.GetServices<IVKMEAIProviderAdapter>().ToList();
        if (registeredAdapters.Count == 0)
        {
            return null;
        }

        VKAIRouteCandidate? selectedCandidate = null;
        VKAIProviderType selectedProvider = default;

        foreach (var candidate in decisionResult.Value.Candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate.Provider) ||
                !Enum.TryParse<VKAIProviderType>(candidate.Provider, ignoreCase: true, out var parsedProvider) ||
                !Enum.IsDefined(parsedProvider))
            {
                continue;
            }

            if (requestedProvider.HasValue && parsedProvider != requestedProvider.Value)
            {
                continue;
            }

            if (!requestedProvider.HasValue && parsedProvider == VKAIProviderType.Ollama)
            {
                continue;
            }

            if (!registeredAdapters.Any(a => a.Provider == parsedProvider))
            {
                continue;
            }

            selectedCandidate = candidate;
            selectedProvider = parsedProvider;
            break;
        }

        if (selectedCandidate is null)
        {
            return null;
        }

        VKAIMEAIProviderSettings? baseSettings = null;
        if (meaiOptions is not null &&
            meaiOptions.ProviderSettings.Count > 0 &&
            TryResolveCandidateProviderSettings(selectedCandidate, meaiOptions, out _, out var resolvedSettings))
        {
            baseSettings = resolvedSettings;
        }

        VKSensitiveString? resolvedApiKey = null;
        var hasCredentialRef = !string.IsNullOrWhiteSpace(selectedCandidate.CredentialRef);
        if (hasCredentialRef)
        {
            var credentialResolver = serviceProvider.GetService<IVKAICredentialResolver>();
            if (credentialResolver is null)
            {
                throw new AISecurityException(VKAIErrors.AuthenticationFailed, 1.0f);
            }

            var scopeKey = new VKAIScopeKey(
                !string.IsNullOrWhiteSpace(selectedCandidate.ConnectionId) ? selectedCandidate.ConnectionId : "default");
            var credentialResult = await credentialResolver
                .ResolveAsync(scopeKey, selectedCandidate.CredentialRef!, cancellationToken)
                .ConfigureAwait(false);
            if (credentialResult.IsFailure)
            {
                throw new AISecurityException(credentialResult.FirstError, 1.0f);
            }

            resolvedApiKey = credentialResult.Value;
        }

        var candidateEndpoint = selectedCandidate.Endpoint?.ToString();
        if (resolvedApiKey is null &&
            string.IsNullOrWhiteSpace(candidateEndpoint) &&
            requestedProvider == selectedProvider)
        {
            return null;
        }

        return (baseSettings ?? new VKAIMEAIProviderSettings { Provider = selectedProvider }) with
        {
            Provider = selectedProvider,
            ApiKey = resolvedApiKey ?? baseSettings?.ApiKey,
            Endpoint = !string.IsNullOrWhiteSpace(candidateEndpoint) ? candidateEndpoint : baseSettings?.Endpoint
        };
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The underlying IImageGenerator lifecycle is managed by ImageGeneratorBuilder and the dependency injection container.")]
    public static IImageGenerator CreateImageGenerator(
        VKAIMEAIProviderSettings options,
        VKAIMEAIClientChainSettings chainSettings,
        IServiceProvider serviceProvider)
    {
        VKGuard.NotNull(options);
        VKGuard.NotNull(chainSettings);
        VKGuard.NotNull(serviceProvider);

        var httpFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();
        var httpClient = ResolveHttpClient(httpFactory, options.Provider);
        var adapter = ResolveAdapter(serviceProvider, options.Provider);
        var baseGenerator = adapter.CreateImageGenerator(options, httpClient);

        var builder = baseGenerator.AsBuilder();

        if (chainSettings.EnableOpenTelemetry)
        {
            builder.UseOpenTelemetry(sourceName: VKAIMEAIBlock.Instance.ActivitySourceName, configure: t =>
            {
                t.EnableSensitiveData = false;
            });
        }

        if (chainSettings.EnableAudit)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
            builder.Use(inner => new AuditImageGenerator(inner, logger, timeProvider));
        }

        if (chainSettings.EnableInjectionGuard)
        {
            var injectionDetector = serviceProvider.GetRequiredService<IVKInjectionDetector>();
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(VKAIMEAIDiagnosticsConstants.ServiceName);
            builder.Use(inner => new PromptInjectionImageGenerator(inner, injectionDetector, logger));
        }

        if (chainSettings.EnablePrivacy)
        {
            var privacyFilter = serviceProvider.GetRequiredService<IVKPrivacyFilter>();
            builder.Use(inner => new PrivacyImageGenerator(inner, privacyFilter));
        }

        return builder.Build();
    }

    private const int MaxCachedCandidateClients = 256;

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Static candidate clients are tracked in candidateClients; dynamic CredentialRef clients are owned and disposed per-attempt by AttemptScopedChatClient.")]
    private static async ValueTask<(IChatClient Client, bool OwnsLifetime)?> ResolveCandidateChatClientAsync(
        VKAIRouteCandidate candidate,
        VKAIScopeKey? scopeKey,
        IChatClient innerClient,
        VKAIMEAIProviderSettings currentProviderSettings,
        VKAIMEAIOptions? meaiOptions,
        BoundedLruCache<string, RefCountedClient> candidateClients,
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
            throw new NotSupportedException(
                $"Candidate connection '{candidate.ConnectionId}' (provider '{candidate.Provider}') is not configured in VKAIMEAIOptions.ProviderSettings.");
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
        var hasCustomCandidateModel = !string.IsNullOrWhiteSpace(candidateModel) &&
                                      !string.Equals(candidateModel, targetSettings.ChatModelId, StringComparison.OrdinalIgnoreCase);
        var candidateEndpoint = candidate.Endpoint?.ToString();
        var effectiveSettings = targetSettings with
        {
            ApiKey = resolvedApiKey ?? targetSettings.ApiKey,
            Endpoint = !string.IsNullOrWhiteSpace(candidateEndpoint) ? candidateEndpoint : targetSettings.Endpoint,
            ChatModelId = hasCustomCandidateModel ? candidateModel : targetSettings.ChatModelId
        };

        if (IsSameProviderSettings(effectiveSettings, currentProviderSettings))
        {
            return (innerClient, false);
        }

        if (hasCredentialRef)
        {
            var dynamicHttpClient = ResolveHttpClient(httpFactory, effectiveSettings.Provider);
            var dynamicAdapter = ResolveAdapter(serviceProvider, effectiveSettings.Provider);
            var dynamicClient = dynamicAdapter.CreateChatClient(effectiveSettings, dynamicHttpClient);
            return (dynamicClient, true);
        }

        var cacheKey = hasCustomCandidateModel ? $"{matchedKey}:{candidateModel}" : matchedKey;
        if (!string.IsNullOrWhiteSpace(candidateEndpoint))
        {
            cacheKey = $"{cacheKey}:{candidateEndpoint}";
        }

        if (candidateClients.TryGetValue(cacheKey, out var cachedEntry) &&
            cachedEntry.TryAcquireLease(out var cachedLease))
        {
            return (cachedLease!, true);
        }

        var candidateHttpClient = ResolveHttpClient(httpFactory, effectiveSettings.Provider);
        var candidateAdapter = ResolveAdapter(serviceProvider, effectiveSettings.Provider);
        var createdClient = candidateAdapter.CreateChatClient(effectiveSettings, candidateHttpClient);
        var createdEntry = new RefCountedClient(createdClient);

        if (candidateClients.TryAdd(cacheKey, createdEntry, out var winnerEntry))
        {
            if (createdEntry.TryAcquireLease(out var newLease))
            {
                return (newLease!, true);
            }

            return (createdClient, true);
        }

        // Another thread inserted the entry first; release our redundant entry and lease from the winner.
        createdEntry.Release();
        if (winnerEntry.TryAcquireLease(out var winnerLease))
        {
            return (winnerLease!, true);
        }

        // Rare concurrent eviction between TryAdd and TryAcquireLease: hand a single-attempt client directly.
        var fallbackClient = candidateAdapter.CreateChatClient(effectiveSettings, candidateHttpClient);
        return (fallbackClient, true);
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
               string.Equals(left.ChatModelId, right.ChatModelId, StringComparison.OrdinalIgnoreCase);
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

    private static void DisposeCandidateClients(BoundedLruCache<string, RefCountedClient> candidateClients)
    {
        foreach (var entry in candidateClients.Drain())
        {
            entry.Release();
        }
    }

    private sealed class RefCountedClient(IChatClient innerClient)
    {
        private int _refCount = 1;

        public bool TryAcquireLease(out IChatClient? leasedClient)
        {
            while (true)
            {
                int current = Volatile.Read(ref _refCount);
                if (current <= 0)
                {
                    leasedClient = null;
                    return false;
                }

                if (Interlocked.CompareExchange(ref _refCount, current + 1, current) == current)
                {
                    leasedClient = new LeasedChatClient(this, innerClient);
                    return true;
                }
            }
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _refCount) == 0)
            {
                innerClient.Dispose();
            }
        }
    }

    private sealed class LeasedChatClient(RefCountedClient owner, IChatClient innerClient)
        : DelegatingChatClient(innerClient)
    {
        private int _disposed;

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release();
            }
        }
    }

    /// <summary>
    /// Enforces single tool-invocation ownership per call chain (MEA-01):
    /// when an upstream runtime (e.g. AgentFramework) sets <c>vk.autoInvokeTools = false</c>,
    /// this gate bypasses the inner MEAI <see cref="FunctionInvokingChatClient"/>.
    /// Avoids mutating shared Singleton <see cref="FunctionInvokingChatClient"/> state across concurrent requests.
    /// </summary>
    private sealed class FunctionInvocationGateChatClient : DelegatingChatClient
    {
        private const int MaxRoundClientCacheEntries = 64;

        private readonly IChatClient _directInnerClient;
        private readonly NonDisposingChatClient _nonDisposingInnerClient;
        private readonly IChatClient _defaultFunctionInvokingClient;
        private readonly ConcurrentDictionary<int, IChatClient> _roundClients = new();

        public FunctionInvocationGateChatClient(IChatClient directInnerClient)
            : base(VKGuard.NotNull(directInnerClient))
        {
            _directInnerClient = directInnerClient;
            _nonDisposingInnerClient = new NonDisposingChatClient(directInnerClient);
            _defaultFunctionInvokingClient = new ChatClientBuilder(_nonDisposingInnerClient)
                .UseFunctionInvocation()
                .Build();
        }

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
                    maxRounds > 0)
                {
                    int clampedRounds = Math.Clamp(maxRounds, 1, MaxRoundClientCacheEntries);
                    if (_roundClients.TryGetValue(clampedRounds, out var cachedClient))
                    {
                        return cachedClient;
                    }

                    var created = BuildFunctionInvokingClient(clampedRounds);
                    if (_roundClients.TryAdd(clampedRounds, created))
                    {
                        return created;
                    }

                    created.Dispose();
                    return _roundClients[clampedRounds];
                }
            }

            return _defaultFunctionInvokingClient;
        }

        private IChatClient BuildFunctionInvokingClient(int maxRounds)
            => new ChatClientBuilder(_nonDisposingInnerClient)
                .UseFunctionInvocation(configure: fic => fic.MaximumIterationsPerRequest = maxRounds)
                .Build();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _defaultFunctionInvokingClient.Dispose();
                foreach (var (_, client) in _roundClients)
                {
                    client.Dispose();
                }

                _roundClients.Clear();
                _nonDisposingInnerClient.Dispose();
            }

            base.Dispose(disposing);
        }

        private sealed class NonDisposingChatClient(IChatClient innerClient) : DelegatingChatClient(innerClient)
        {
            protected override void Dispose(bool disposing)
            {
                // Intentionally leave the shared _directInnerClient open.
            }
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
