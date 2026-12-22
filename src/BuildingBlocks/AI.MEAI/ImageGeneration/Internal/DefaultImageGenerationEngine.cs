#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI.MEAI.Common.Shared;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.ImageGeneration.Internal;

/// <summary>
/// Adapts Microsoft.Extensions.AI IImageGenerator to the pure VK.Blocks.AI IVKImageGenerationEngine port.
/// Adheres to CS.01, CS.03, CS.06, AP.01.
/// </summary>
internal sealed class DefaultImageGenerationEngine : IVKImageGenerationEngine
{
    private readonly IImageGenerator? _defaultClient;
    private readonly IServiceProvider _serviceProvider;
    private readonly TimeProvider _timeProvider;
    private readonly VKImageGenerationOptions? _imageOptions;
    private readonly VKAIMEAIOptions? _extensionsOptions;

    [ActivatorUtilitiesConstructor]
    public DefaultImageGenerationEngine(
        IServiceProvider serviceProvider,
        TimeProvider? timeProvider = null,
        VKImageGenerationOptions? imageOptions = null,
        VKAIMEAIOptions? extensionsOptions = null)
        : this(null, serviceProvider, timeProvider, imageOptions, extensionsOptions)
    {
    }

    internal DefaultImageGenerationEngine(
        IImageGenerator? client,
        IServiceProvider serviceProvider,
        TimeProvider? timeProvider = null,
        VKImageGenerationOptions? imageOptions = null,
        VKAIMEAIOptions? extensionsOptions = null)
    {
        _defaultClient = client;
        _serviceProvider = VKGuard.NotNull(serviceProvider);
        _timeProvider = timeProvider ?? serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        _imageOptions = imageOptions ?? serviceProvider.GetService<VKImageGenerationOptions>();
        _extensionsOptions = extensionsOptions ?? serviceProvider.GetService<VKAIMEAIOptions>();
    }

    private IImageGenerator ResolveClient(VKAIProviderType? provider)
    {
        if (provider.HasValue)
        {
            return _serviceProvider.GetKeyedService<IImageGenerator>(provider.Value)
                ?? throw new NotSupportedException($"AI provider '{provider.Value}' is not configured.");
        }

        return _defaultClient
            ?? _serviceProvider.GetService<IImageGenerator>()
            ?? throw new NotSupportedException("No default image generator client is configured.");
    }

    public async Task<VKResult<VKImageGenerationResponse>> GenerateAsync(
        string prompt,
        IVKAIArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(prompt);

        try
        {
            var startTimestamp = _timeProvider.GetTimestamp();
            var request = new ImageGenerationRequest(prompt);
            var options = new ImageGenerationOptions();
            var imgArgs = args as VKImageGenerationArgs;
            var effectiveProvider = (args as IVKAIProviderOptions)?.Provider ?? _imageOptions?.Provider;

            var rawModelId = !string.IsNullOrEmpty(imgArgs?.ModelId) ? imgArgs.ModelId : _imageOptions?.ModelId;
            if (!string.IsNullOrEmpty(rawModelId))
            {
                options.ModelId = ResolveDeploymentIfMapped(rawModelId, effectiveProvider);
            }

            var width = imgArgs?.Width ?? _imageOptions?.Width;
            var height = imgArgs?.Height ?? _imageOptions?.Height;
            if (width.HasValue && height.HasValue)
            {
                options.ImageSize = new Size(width.Value, height.Value);
            }

            var aspectRatio = !string.IsNullOrEmpty(imgArgs?.AspectRatio) ? imgArgs.AspectRatio : _imageOptions?.AspectRatio;
            if (!string.IsNullOrEmpty(aspectRatio))
            {
                options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
                options.AdditionalProperties["AspectRatio"] = aspectRatio;
            }

            var client = ResolveClient(effectiveProvider);
            var response = await client.GenerateAsync(request, options, cancellationToken).ConfigureAwait(false);
            string imageSource = string.Empty;
            string? mimeType = null;

            if (response.Contents is not null)
            {
                foreach (var content in response.Contents)
                {
                    if (content is UriContent uriContent && uriContent.Uri is not null)
                    {
                        imageSource = uriContent.Uri.ToString();
                        mimeType = uriContent.MediaType;
                        break;
                    }
                    if (content is DataContent dataContent && dataContent.Data.Length > 0)
                    {
                        imageSource = Convert.ToBase64String(dataContent.Data.ToArray());
                        mimeType = dataContent.MediaType ?? "image/png";
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(imageSource))
            {
                return VKResult.Failure<VKImageGenerationResponse>(VKAIErrors.ImageGenerationFailed);
            }

            var elapsedSeconds = _timeProvider.GetElapsedTime(startTimestamp).TotalSeconds;

            var result = new VKImageGenerationResponse
            {
                ImageSource = imageSource,
                MimeType = mimeType,
                Metadata = new Dictionary<string, object?>
                {
                    ["DurationSeconds"] = elapsedSeconds
                }
            };

            return VKResult.Success(result);
        }
        catch (Exception ex)
        {
            return AIMEAIErrorMapper.MapToResult<VKImageGenerationResponse>(ex, _timeProvider, _serviceProvider.GetServices<IVKMEAIProviderAdapter>());
        }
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
