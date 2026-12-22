using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Chat.Internal;

/// <summary>
/// Adapts Microsoft.Extensions.AI IChatClient to the pure VK.Blocks.AI IVKChatEngine port.
/// Adheres to CS.01, CS.03, CS.06, AP.01, and maps all VKChatArgs options, tool calls, and token usage.
/// </summary>
internal sealed class DefaultChatEngine : IVKChatEngine
{
    private readonly IChatClient? _defaultChatClient;
    private readonly IVKJsonSerializer _jsonSerializer;
    private readonly IServiceProvider _serviceProvider;
    private readonly VKAIMEAIOptions? _extensionsOptions;
    private readonly VKChatOptions? _chatOptions;
    private readonly IEnumerable<IVKAtomicTool> _registeredTools;
    private readonly IEnumerable<IVKAtomicToolFilter> _toolFilters;
    private readonly IReadOnlyList<IVKMEAIProviderAdapter> _providerAdapters;
    private readonly ResponseSchemaCache? _schemaCache;
    private readonly IVKAtomicToolApprovalHandler? _approvalHandler;
    private readonly VKAIMEAIAtomicToolsOptions? _atomicToolsOptions;
    private readonly TimeProvider _timeProvider;
    private readonly IVKAIRoutingPolicy? _routingPolicy;

    [ActivatorUtilitiesConstructor]
    public DefaultChatEngine(
        IVKJsonSerializer jsonSerializer,
        IServiceProvider serviceProvider,
        VKAIMEAIOptions? extensionsOptions = null,
        VKChatOptions? chatOptions = null,
        IEnumerable<IVKAtomicTool>? registeredTools = null,
        IEnumerable<IVKAtomicToolFilter>? toolFilters = null,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters = null,
        ResponseSchemaCache? schemaCache = null,
        IVKAtomicToolApprovalHandler? approvalHandler = null,
        VKAIMEAIAtomicToolsOptions? atomicToolsOptions = null,
        TimeProvider? timeProvider = null,
        IVKAIRoutingPolicy? routingPolicy = null)
        : this(
            chatClient: null,
            jsonSerializer,
            serviceProvider,
            extensionsOptions,
            chatOptions,
            registeredTools,
            toolFilters,
            providerAdapters,
            schemaCache,
            approvalHandler,
            atomicToolsOptions,
            timeProvider,
            routingPolicy)
    {
    }

    internal DefaultChatEngine(
        IChatClient? chatClient,
        IVKJsonSerializer jsonSerializer,
        IServiceProvider serviceProvider,
        VKAIMEAIOptions? extensionsOptions = null,
        VKChatOptions? chatOptions = null,
        IEnumerable<IVKAtomicTool>? registeredTools = null,
        IEnumerable<IVKAtomicToolFilter>? toolFilters = null,
        IEnumerable<IVKMEAIProviderAdapter>? providerAdapters = null,
        ResponseSchemaCache? schemaCache = null,
        IVKAtomicToolApprovalHandler? approvalHandler = null,
        VKAIMEAIAtomicToolsOptions? atomicToolsOptions = null,
        TimeProvider? timeProvider = null,
        IVKAIRoutingPolicy? routingPolicy = null)
    {
        _defaultChatClient = chatClient;
        _jsonSerializer = VKGuard.NotNull(jsonSerializer);
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        _extensionsOptions = extensionsOptions;
        _chatOptions = chatOptions;
        _registeredTools = registeredTools ?? [];
        _toolFilters = toolFilters ?? [];
        _providerAdapters = [.. (providerAdapters ?? _serviceProvider.GetServices<IVKMEAIProviderAdapter>())];
        _schemaCache = schemaCache;
        _approvalHandler = approvalHandler ?? _serviceProvider.GetService<IVKAtomicToolApprovalHandler>();
        _atomicToolsOptions = atomicToolsOptions ?? _serviceProvider.GetService<VKAIMEAIAtomicToolsOptions>();
        _timeProvider = timeProvider ?? _serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        _routingPolicy = routingPolicy ?? _serviceProvider.GetService<IVKAIRoutingPolicy>();
    }

    private bool ShouldUseRoutingPolicy(VKAIProviderType? provider, string? routingProfile)
        => _routingPolicy is { IsNoOp: false } &&
           (_defaultChatClient is not null || _extensionsOptions is { ProviderSettings.Count: > 0 }) &&
           (!provider.HasValue || !string.IsNullOrWhiteSpace(routingProfile));

    private IChatClient ResolveStaticChatClient(VKAIProviderType? provider, string? routingProfile)
    {
        if (ShouldUseRoutingPolicy(provider, routingProfile))
        {
            return GetDefaultChatClient();
        }

        if (provider.HasValue)
        {
            return _serviceProvider.GetKeyedService<IChatClient>(provider.Value)
                ?? throw new NotSupportedException($"AI provider '{provider.Value}' is not configured.");
        }

        return GetDefaultChatClient();
    }

    private IChatClient GetDefaultChatClient()
    {
        if (_defaultChatClient is not null)
        {
            return _defaultChatClient;
        }

        if (_extensionsOptions is { ProviderSettings.Count: 0 })
        {
            throw new InvalidOperationException("No AI providers configured in VKAIMEAIOptions.Providers.");
        }

        return _serviceProvider.GetService<IChatClient>()
            ?? throw new InvalidOperationException("No AI providers configured in VKAIMEAIOptions.Providers.");
    }

    public async Task<VKResult<VKChatResponse>> SendAsync(
        IEnumerable<VKChatMessage> messages,
        VKChatArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(messages);

        IChatClient? dynamicClient = null;
        try
        {
            var chatMessages = ChatMessageMapper.Map(messages);
            if (chatMessages.Count == 0)
            {
                return VKResult.Failure<VKChatResponse>(VKAIErrors.InvalidRequest("Messages must not be empty."));
            }

            var options = BuildChatOptions(args);
            var explicitProvider = args?.Provider;
            var fallbackProvider = explicitProvider ?? _chatOptions?.Provider;
            IChatClient client;

            if (!ShouldUseRoutingPolicy(explicitProvider, args?.RoutingProfile))
            {
                var dynamicResolved = await AIMEAIClientFactory
                    .TryResolveDynamicChatClientAsync(explicitProvider, args?.ModelId, _extensionsOptions, _serviceProvider, cancellationToken)
                    .ConfigureAwait(false);
                if (dynamicResolved.HasValue)
                {
                    dynamicClient = dynamicResolved.Value.Client;
                    client = dynamicClient;
                    if (string.IsNullOrWhiteSpace(args?.ModelId) &&
                        !string.IsNullOrWhiteSpace(dynamicResolved.Value.Settings.ChatModelId))
                    {
                        options ??= new ChatOptions();
                        options.ModelId = dynamicResolved.Value.Settings.ChatModelId;
                    }
                }
                else
                {
                    client = ResolveStaticChatClient(fallbackProvider, args?.RoutingProfile);
                }
            }
            else
            {
                client = ResolveStaticChatClient(fallbackProvider, args?.RoutingProfile);
            }

            var response = await client.GetResponseAsync(chatMessages, options, cancellationToken).ConfigureAwait(false);
            var result = ChatMessageMapper.MapToVKResponse(response);

            return VKResult.Success(result);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKChatResponse>(ex, _timeProvider, _providerAdapters);
        }
        finally
        {
            dynamicClient?.Dispose();
        }
    }

    public async IAsyncEnumerable<VKResult<VKChatStreamingResponse>> SendStreamingAsync(
        IEnumerable<VKChatMessage> messages,
        VKChatArgs? args = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(messages);

        IChatClient? dynamicClient = null;
        IAsyncEnumerator<ChatResponseUpdate>? enumerator = null;
        Exception? caughtInitException = null;
        bool hasEmptyMessages = false;

        try
        {
            var chatMessages = ChatMessageMapper.Map(messages);
            if (chatMessages.Count == 0)
            {
                hasEmptyMessages = true;
            }
            else
            {
                var options = BuildChatOptions(args);
                var explicitProvider = args?.Provider;
                var fallbackProvider = explicitProvider ?? _chatOptions?.Provider;
                IChatClient client;

                if (!ShouldUseRoutingPolicy(explicitProvider, args?.RoutingProfile))
                {
                    var dynamicResolved = await AIMEAIClientFactory
                        .TryResolveDynamicChatClientAsync(explicitProvider, args?.ModelId, _extensionsOptions, _serviceProvider, cancellationToken)
                        .ConfigureAwait(false);
                    if (dynamicResolved.HasValue)
                    {
                        dynamicClient = dynamicResolved.Value.Client;
                        client = dynamicClient;
                        if (string.IsNullOrWhiteSpace(args?.ModelId) &&
                            !string.IsNullOrWhiteSpace(dynamicResolved.Value.Settings.ChatModelId))
                        {
                            options ??= new ChatOptions();
                            options.ModelId = dynamicResolved.Value.Settings.ChatModelId;
                        }
                    }
                    else
                    {
                        client = ResolveStaticChatClient(fallbackProvider, args?.RoutingProfile);
                    }
                }
                else
                {
                    client = ResolveStaticChatClient(fallbackProvider, args?.RoutingProfile);
                }

                enumerator = client.GetStreamingResponseAsync(chatMessages, options, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            caughtInitException = ex;
        }

        if (hasEmptyMessages)
        {
            dynamicClient?.Dispose();
            yield return VKResult.Failure<VKChatStreamingResponse>(VKAIErrors.InvalidRequest("Messages must not be empty."));
            yield break;
        }

        if (caughtInitException is not null)
        {
            dynamicClient?.Dispose();
            yield return AIMEAIErrorMapper.MapToResult<VKChatStreamingResponse>(caughtInitException, _timeProvider, _providerAdapters);
            yield break;
        }

        if (enumerator is null)
        {
            dynamicClient?.Dispose();
            yield break;
        }

        VKAITokenUsage? pendingUsage = null;
        string? lastModelId = null;
        IDictionary<string, object?>? lastMetadata = null;

        try
        {
            while (true)
            {
                bool hasNext;
                ChatResponseUpdate update;
                Exception? moveException = null;

                try
                {
                    hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    update = hasNext ? enumerator.Current : null!;
                }
                catch (Exception ex)
                {
                    moveException = ex;
                    hasNext = false;
                    update = null!;
                }

                if (moveException is not null)
                {
                    yield return AIMEAIErrorMapper.MapToResult<VKChatStreamingResponse>(moveException, _timeProvider, _providerAdapters);
                    yield break;
                }

                if (!hasNext)
                {
                    break;
                }

                lastModelId = update.ModelId ?? lastModelId;
                string? reasoningDelta = null;
                List<VKToolCall>? toolCalls = null;

                if (update.Contents is not null)
                {
                    foreach (var content in update.Contents)
                    {
                        if (content is TextReasoningContent trc && !string.IsNullOrEmpty(trc.Text))
                        {
                            reasoningDelta = reasoningDelta is null ? trc.Text : reasoningDelta + trc.Text;
                        }
                        else if (content is UsageContent uc && uc.Details is not null)
                        {
                            pendingUsage = new VKAITokenUsage
                            {
                                InputTokens = uc.Details.InputTokenCount.GetValueOrDefault(),
                                OutputTokens = uc.Details.OutputTokenCount.GetValueOrDefault()
                            };
                        }
                        else if (content is FunctionCallContent fcc)
                        {
                            toolCalls ??= [];
                            var toolArgs = new Dictionary<string, object>();
                            if (fcc.Arguments is not null)
                            {
                                foreach (var (k, v) in fcc.Arguments)
                                {
                                    if (v is not null)
                                    {
                                        toolArgs[k] = v;
                                    }
                                }
                            }

                            toolCalls.Add(new VKToolCall
                            {
                                Id = fcc.CallId,
                                Name = fcc.Name,
                                Arguments = toolArgs
                            });
                        }
                    }
                }

                Dictionary<string, object?>? chunkMetadata = update.AdditionalProperties is not null
                    ? new Dictionary<string, object?>(update.AdditionalProperties)
                    : null;
                if (toolCalls is not null)
                {
                    chunkMetadata ??= [];
                    chunkMetadata["vk.toolCalls"] = toolCalls;
                }

                if (chunkMetadata is not null)
                {
                    lastMetadata = chunkMetadata;
                }

                var hasText = !string.IsNullOrEmpty(update.Text);
                var hasReasoning = !string.IsNullOrEmpty(reasoningDelta);

                if (hasText || hasReasoning || toolCalls is not null)
                {
                    yield return VKResult.Success(new VKChatStreamingResponse
                    {
                        Delta = update.Text ?? string.Empty,
                        Role = VKChatRole.Assistant,
                        ModelId = update.ModelId,
                        ReasoningDelta = reasoningDelta,
                        IsFinal = false,
                        Metadata = chunkMetadata
                    });
                }
            }

            yield return VKResult.Success(new VKChatStreamingResponse
            {
                Delta = string.Empty,
                Role = VKChatRole.Assistant,
                ModelId = lastModelId,
                IsFinal = true,
                Usage = pendingUsage,
                Metadata = lastMetadata
            });
        }
        finally
        {
            try
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Suppress disposal exceptions after terminal yield or abort.
            }

            try
            {
                dynamicClient?.Dispose();
            }
            catch
            {
                // Suppress disposal exceptions after terminal yield or abort.
            }
        }
    }

    public async Task<VKResult<VKChatStructuredResponse<T>>> SendStructuredAsync<T>(
        IEnumerable<VKChatMessage> messages,
        VKChatArgs? args = null,
        CancellationToken cancellationToken = default) where T : class
    {
        VKGuard.NotNull(messages);

        IChatClient? dynamicClient = null;
        try
        {
            var chatMessages = ChatMessageMapper.Map(messages);
            if (chatMessages.Count == 0)
            {
                return VKResult.Failure<VKChatStructuredResponse<T>>(VKAIErrors.InvalidRequest("Messages must not be empty."));
            }

            var options = BuildChatOptions(args) ?? new ChatOptions();
            var explicitProvider = args?.Provider;
            var fallbackProvider = explicitProvider ?? _chatOptions?.Provider;
            VKAIProviderType? dynamicProvider = null;
            IChatClient client;

            if (!ShouldUseRoutingPolicy(explicitProvider, args?.RoutingProfile))
            {
                var dynamicResolved = await AIMEAIClientFactory
                    .TryResolveDynamicChatClientAsync(explicitProvider, args?.ModelId, _extensionsOptions, _serviceProvider, cancellationToken)
                    .ConfigureAwait(false);
                if (dynamicResolved.HasValue)
                {
                    dynamicClient = dynamicResolved.Value.Client;
                    dynamicProvider = dynamicResolved.Value.Settings.Provider;
                    client = dynamicClient;
                    if (string.IsNullOrWhiteSpace(args?.ModelId) &&
                        !string.IsNullOrWhiteSpace(dynamicResolved.Value.Settings.ChatModelId))
                    {
                        options.ModelId = dynamicResolved.Value.Settings.ChatModelId;
                    }
                }
                else
                {
                    client = ResolveStaticChatClient(fallbackProvider, args?.RoutingProfile);
                }
            }
            else
            {
                client = ResolveStaticChatClient(fallbackProvider, args?.RoutingProfile);
            }

            if (options.ResponseFormat is null)
            {
                var rawSchema = AIJsonUtilities.CreateJsonSchema(typeof(T)).GetRawText();
                var effectiveProvider = dynamicProvider ?? ChatOptionsTranslator.ResolveEffectiveProvider(
                    fallbackProvider,
                    args?.ModelId ?? _chatOptions?.ModelId,
                    _extensionsOptions);
                var translatedSchema = _schemaCache is not null
                    ? _schemaCache.GetOrTranslate(rawSchema, effectiveProvider, _providerAdapters)
                    : ResponseSchemaCache.TranslateUncached(rawSchema, effectiveProvider, _providerAdapters);
                options.ResponseFormat = ChatResponseFormat.ForJsonSchema(translatedSchema, schemaName: typeof(T).Name);

                options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
                options.AdditionalProperties[ChatOptionsTranslator.RawResponseSchemaProperty] = rawSchema;
                if (effectiveProvider.HasValue)
                {
                    options.AdditionalProperties[ChatOptionsTranslator.ResponseSchemaProviderProperty] = effectiveProvider.Value;
                }
            }

            var response = await client.GetResponseAsync(chatMessages, options, cancellationToken).ConfigureAwait(false);
            var text = response.Text;

            if (string.IsNullOrWhiteSpace(text))
            {
                return VKResult.Failure<VKChatStructuredResponse<T>>(VKAIErrors.EmptyResponse);
            }

            T? data;
            try
            {
                data = _jsonSerializer.Deserialize<T>(text);
            }
            catch (Exception ex)
            {
                return VKResult.Failure<VKChatStructuredResponse<T>>(
                    VKAIErrors.StructuredDeserializationFailed($"Failed to deserialize JSON into {typeof(T).Name}: {ex.Message}"));
            }

            if (data is null)
            {
                return VKResult.Failure<VKChatStructuredResponse<T>>(
                    VKAIErrors.StructuredDeserializationFailed($"Deserialization produced null for type {typeof(T).Name}."));
            }

            var usage = response.Usage is not null
                ? new VKAITokenUsage
                {
                    InputTokens = response.Usage.InputTokenCount.GetValueOrDefault(),
                    OutputTokens = response.Usage.OutputTokenCount.GetValueOrDefault()
                }
                : null;

            var metadata = response.AdditionalProperties is not null
                ? new Dictionary<string, object?>(response.AdditionalProperties)
                : null;

            var structured = new VKChatStructuredResponse<T>
            {
                Data = data,
                ModelId = response.ModelId,
                FinishReason = response.FinishReason?.ToString(),
                Usage = usage,
                Metadata = metadata
            };

            return VKResult.Success(structured);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKChatStructuredResponse<T>>(ex, _timeProvider, _providerAdapters);
        }
        finally
        {
            dynamicClient?.Dispose();
        }
    }

    private ChatOptions? BuildChatOptions(VKChatArgs? args)
        => ChatOptionsTranslator.Translate(
            args,
            _chatOptions,
            _extensionsOptions,
            _registeredTools,
            _toolFilters,
            _providerAdapters,
            _schemaCache,
            approvalHandler: _approvalHandler,
            maxResultLength: _atomicToolsOptions?.MaxResultLength);
}
