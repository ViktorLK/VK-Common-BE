using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using OpenAI;
using VK.Blocks.Core;

namespace VK.Blocks.AI.MEAI.OpenAI.Common.Shared;

/// <summary>
/// Routes Azure OpenAI per-request <see cref="EmbeddingGenerationOptions.ModelId"/> overrides to the corresponding
/// deployment-scoped <see cref="IEmbeddingGenerator{TInput, TEmbedding}"/>.
/// </summary>
internal sealed class AzureDeploymentRoutingEmbeddingGenerator : DelegatingEmbeddingGenerator<string, Embedding<float>>
{
    private const int MaxCachedGenerators = 64;

    private readonly OpenAIClient _rootClient;
    private readonly VKAIMEAIProviderSettings _providerSettings;
    private readonly string _defaultDeployment;
    private readonly ConcurrentDictionary<string, IEmbeddingGenerator<string, Embedding<float>>> _generators =
        new(StringComparer.OrdinalIgnoreCase);
    private int _disposed;

    public AzureDeploymentRoutingEmbeddingGenerator(
        OpenAIClient rootClient,
        VKAIMEAIProviderSettings providerSettings,
        string defaultDeployment,
        IEmbeddingGenerator<string, Embedding<float>> defaultGenerator)
        : base(VKGuard.NotNull(defaultGenerator))
    {
        _rootClient = VKGuard.NotNull(rootClient);
        _providerSettings = VKGuard.NotNull(providerSettings);
        _defaultDeployment = VKGuard.NotNullOrWhiteSpace(defaultDeployment);
    }

    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var (targetGenerator, isEphemeral) = ResolveGenerator(options);
        try
        {
            return await targetGenerator.GenerateAsync(values, options, cancellationToken).ConfigureAwait(false);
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
        Justification = "Ownership of created embedding generators is stored in _generators or disposed by the caller when ephemeral.")]
    private (IEmbeddingGenerator<string, Embedding<float>> Generator, bool IsEphemeral) ResolveGenerator(
        EmbeddingGenerationOptions? options)
    {
        if (string.IsNullOrWhiteSpace(options?.ModelId))
        {
            return (InnerGenerator, false);
        }

        var targetDeployment = _providerSettings.ResolveModelOrDeployment(options.ModelId) ?? options.ModelId;
        if (string.IsNullOrWhiteSpace(targetDeployment) ||
            string.Equals(targetDeployment, _defaultDeployment, StringComparison.OrdinalIgnoreCase))
        {
            return (InnerGenerator, false);
        }

        if (_generators.TryGetValue(targetDeployment, out var cached))
        {
            return (cached, false);
        }

        var created = _rootClient.GetEmbeddingClient(targetDeployment).AsIEmbeddingGenerator();
        if (_generators.Count < MaxCachedGenerators)
        {
            if (_generators.TryAdd(targetDeployment, created))
            {
                return (created, false);
            }

            created.Dispose();
            if (_generators.TryGetValue(targetDeployment, out var winner))
            {
                return (winner, false);
            }
        }

        return (created, true);
    }
}
