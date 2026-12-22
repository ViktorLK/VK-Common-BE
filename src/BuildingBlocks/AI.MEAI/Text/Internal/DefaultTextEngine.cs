using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.Text.Internal;

/// <summary>
/// Adapts Microsoft.Extensions.AI IChatClient to the pure VK.Blocks.AI IVKTextEngine port.
/// Adheres to CS.01, CS.03.
/// </summary>
internal sealed class DefaultTextEngine : IVKTextEngine
{
    private readonly IChatClient? _defaultChatClient;
    private readonly IServiceProvider _serviceProvider;
    private readonly VKTextOptions? _textOptions;
    private readonly VKAIMEAIOptions? _extensionsOptions;
    private readonly TimeProvider _timeProvider;

    [ActivatorUtilitiesConstructor]
    public DefaultTextEngine(
        IServiceProvider serviceProvider,
        VKTextOptions? textOptions = null,
        VKAIMEAIOptions? extensionsOptions = null,
        TimeProvider? timeProvider = null)
        : this(chatClient: null, serviceProvider, textOptions, extensionsOptions, timeProvider)
    {
    }

    internal DefaultTextEngine(
        IChatClient? chatClient,
        IServiceProvider serviceProvider,
        VKTextOptions? textOptions = null,
        VKAIMEAIOptions? extensionsOptions = null,
        TimeProvider? timeProvider = null)
    {
        _defaultChatClient = chatClient;
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        _textOptions = textOptions ?? serviceProvider.GetService<VKTextOptions>();
        _extensionsOptions = extensionsOptions ?? serviceProvider.GetService<VKAIMEAIOptions>();
        _timeProvider = timeProvider ?? serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
    }

    private IChatClient ResolveChatClient(VKAIProviderType? provider)
    {
        if (provider.HasValue)
        {
            return _serviceProvider.GetKeyedService<IChatClient>(provider.Value)
                ?? throw new NotSupportedException($"AI provider '{provider.Value}' is not configured.");
        }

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

    public async Task<VKResult<VKTextResponse>> GenerateAsync(
        string prompt,
        IVKAIArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(prompt);

        IChatClient? dynamicClient = null;
        try
        {
            var explicitProvider = (args as IVKAIProviderOptions)?.Provider;
            var fallbackProvider = explicitProvider ?? _textOptions?.Provider;
            var textModelId = (args as VKTextArgs)?.ModelId;
            var options = BuildOptions(args, fallbackProvider);
            IChatClient client;

            var dynamicResolved = await AIMEAIClientFactory
                .TryResolveDynamicChatClientAsync(explicitProvider, textModelId, _extensionsOptions, _serviceProvider, cancellationToken)
                .ConfigureAwait(false);
            if (dynamicResolved.HasValue)
            {
                dynamicClient = dynamicResolved.Value.Client;
                client = dynamicClient;
                if (string.IsNullOrWhiteSpace(textModelId) &&
                    !string.IsNullOrWhiteSpace(dynamicResolved.Value.Settings.ChatModelId))
                {
                    options ??= new ChatOptions();
                    options.ModelId = dynamicResolved.Value.Settings.ChatModelId;
                }
            }
            else
            {
                client = ResolveChatClient(fallbackProvider);
            }

            var response = await client.GetResponseAsync(prompt, options, cancellationToken).ConfigureAwait(false);
            var content = response.Text ?? string.Empty;

            var res = new VKTextResponse
            {
                Text = content,
                ModelId = response.ModelId,
                FinishReason = response.FinishReason?.ToString(),
                Usage = response.Usage is not null
                    ? new VKAITokenUsage
                    {
                        InputTokens = (int)Math.Clamp(response.Usage.InputTokenCount.GetValueOrDefault(), 0, int.MaxValue),
                        OutputTokens = (int)Math.Clamp(response.Usage.OutputTokenCount.GetValueOrDefault(), 0, int.MaxValue)
                    }
                    : null
            };

            return VKResult.Success(res);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKTextResponse>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
        finally
        {
            dynamicClient?.Dispose();
        }
    }

    public async IAsyncEnumerable<VKResult<VKTextResponse>> GenerateStreamingAsync(
        string prompt,
        IVKAIArgs? args = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        VKGuard.NotNull(prompt);

        var explicitProvider = (args as IVKAIProviderOptions)?.Provider;
        var fallbackProvider = explicitProvider ?? _textOptions?.Provider;
        var textModelId = (args as VKTextArgs)?.ModelId;
        IChatClient? dynamicClient = null;
        IAsyncEnumerator<ChatResponseUpdate>? enumerator = null;
        Exception? caughtInitException = null;

        try
        {
            var options = BuildOptions(args, fallbackProvider);
            IChatClient client;

            var dynamicResolved = await AIMEAIClientFactory
                .TryResolveDynamicChatClientAsync(explicitProvider, textModelId, _extensionsOptions, _serviceProvider, cancellationToken)
                .ConfigureAwait(false);
            if (dynamicResolved.HasValue)
            {
                dynamicClient = dynamicResolved.Value.Client;
                client = dynamicClient;
                if (string.IsNullOrWhiteSpace(textModelId) &&
                    !string.IsNullOrWhiteSpace(dynamicResolved.Value.Settings.ChatModelId))
                {
                    options ??= new ChatOptions();
                    options.ModelId = dynamicResolved.Value.Settings.ChatModelId;
                }
            }
            else
            {
                client = ResolveChatClient(fallbackProvider);
            }

            enumerator = client.GetStreamingResponseAsync(prompt, options, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception ex)
        {
            caughtInitException = ex;
        }

        if (caughtInitException is not null)
        {
            dynamicClient?.Dispose();
            yield return AIMEAIErrorMapper.MapToResult<VKTextResponse>(caughtInitException, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
            yield break;
        }

        if (enumerator is null)
        {
            dynamicClient?.Dispose();
            yield break;
        }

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
                    yield return AIMEAIErrorMapper.MapToResult<VKTextResponse>(moveException, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
                    yield break;
                }

                if (!hasNext)
                {
                    break;
                }

                VKAITokenUsage? usage = null;
                if (update.Contents is not null)
                {
                    foreach (var content in update.Contents)
                    {
                        if (content is UsageContent uc && uc.Details is not null)
                        {
                            usage = new VKAITokenUsage
                            {
                                InputTokens = (int)Math.Clamp(uc.Details.InputTokenCount.GetValueOrDefault(), 0, int.MaxValue),
                                OutputTokens = (int)Math.Clamp(uc.Details.OutputTokenCount.GetValueOrDefault(), 0, int.MaxValue)
                            };
                        }
                    }
                }

                if (!string.IsNullOrEmpty(update.Text) || update.FinishReason is not null || usage is not null)
                {
                    yield return VKResult.Success(new VKTextResponse
                    {
                        Text = update.Text ?? string.Empty,
                        ModelId = update.ModelId,
                        FinishReason = update.FinishReason?.ToString(),
                        Usage = usage
                    });
                }
            }
        }
        finally
        {
            try
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Suppress disposal exceptions on abort.
            }

            try
            {
                dynamicClient?.Dispose();
            }
            catch
            {
                // Suppress disposal exceptions on abort.
            }
        }
    }

    private ChatOptions? BuildOptions(IVKAIArgs? args, VKAIProviderType? effectiveProvider)
    {
        var textArgs = args as VKTextArgs;
        if (textArgs is null && _textOptions is null)
        {
            return null;
        }

        var rawModelId = textArgs?.ModelId ?? _textOptions?.ModelId;
        var modelId = ResolveDeploymentIfMapped(rawModelId, effectiveProvider);

        var options = new ChatOptions
        {
            Temperature = textArgs?.Temperature ?? _textOptions?.Temperature,
            MaxOutputTokens = textArgs?.MaxTokens ?? _textOptions?.MaxTokens,
            TopP = textArgs?.TopP ?? _textOptions?.TopP,
            FrequencyPenalty = textArgs?.FrequencyPenalty ?? _textOptions?.FrequencyPenalty,
            PresencePenalty = textArgs?.PresencePenalty ?? _textOptions?.PresencePenalty,
            ModelId = modelId
        };

        var stopSequences = textArgs?.StopSequences is { Count: > 0 }
            ? textArgs.StopSequences
            : _textOptions?.StopSequences;

        if (stopSequences is { Count: > 0 })
        {
            options.StopSequences = System.Linq.Enumerable.ToList(stopSequences);
        }

        return options;
    }

    private string? ResolveDeploymentIfMapped(string? modelId, VKAIProviderType? provider)
    {
        if (string.IsNullOrWhiteSpace(modelId) ||
            _extensionsOptions is null ||
            _extensionsOptions.ProviderSettings.Count == 0)
        {
            return modelId;
        }

        var providerSettings = VKAIMEAIBlock.ResolveProviderOptions(_extensionsOptions, provider);
        return providerSettings.ResolveModelOrDeployment(modelId) ?? modelId;
    }
}
