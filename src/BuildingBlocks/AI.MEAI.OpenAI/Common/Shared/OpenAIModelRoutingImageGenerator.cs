#pragma warning disable MEAI001

using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using OpenAI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Routes per-request <see cref="ImageGenerationOptions.ModelId"/> overrides to the corresponding
/// OpenAI <see cref="IImageGenerator"/>.
/// </summary>
internal sealed class OpenAIModelRoutingImageGenerator : DelegatingImageGenerator
{
    private const int MaxCachedGenerators = 64;

    private readonly OpenAIClient _rootClient;
    private readonly VKAIMEAIProviderSettings _providerSettings;
    private readonly string _defaultModel;
    private readonly ConcurrentDictionary<string, IImageGenerator> _generators = new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    public OpenAIModelRoutingImageGenerator(
        OpenAIClient rootClient,
        VKAIMEAIProviderSettings providerSettings,
        string defaultModel,
        IImageGenerator defaultGenerator)
        : base(VKGuard.NotNull(defaultGenerator))
    {
        _rootClient = VKGuard.NotNull(rootClient);
        _providerSettings = VKGuard.NotNull(providerSettings);
        _defaultModel = VKGuard.NotNullOrWhiteSpace(defaultModel);
    }

    public override async Task<ImageGenerationResponse> GenerateAsync(
        ImageGenerationRequest request,
        ImageGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (targetGenerator, isEphemeral) = ResolveGenerator(options);
        try
        {
            return await targetGenerator.GenerateAsync(request, options, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (isEphemeral)
            {
                targetGenerator.Dispose();
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            foreach (var (_, generator) in _generators)
            {
                generator.Dispose();
            }

            _generators.Clear();
        }

        base.Dispose(disposing);
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of created image generators is stored in _generators or disposed by the caller when ephemeral.")]
    private (IImageGenerator Generator, bool IsEphemeral) ResolveGenerator(ImageGenerationOptions? options)
    {
        if (string.IsNullOrWhiteSpace(options?.ModelId))
        {
            return (InnerGenerator, false);
        }

        var targetModel = _providerSettings.ResolveModelOrDeployment(options.ModelId) ?? options.ModelId;
        if (string.IsNullOrWhiteSpace(targetModel) ||
            string.Equals(targetModel, _defaultModel, StringComparison.OrdinalIgnoreCase))
        {
            return (InnerGenerator, false);
        }

        if (_generators.TryGetValue(targetModel, out var cached))
        {
            return (cached, false);
        }

        var created = _rootClient.GetImageClient(targetModel).AsIImageGenerator();
        if (_generators.Count < MaxCachedGenerators)
        {
            if (_generators.TryAdd(targetModel, created))
            {
                return (created, false);
            }

            created.Dispose();
            if (_generators.TryGetValue(targetModel, out var winner))
            {
                return (winner, false);
            }
        }

        return (created, true);
    }
}
