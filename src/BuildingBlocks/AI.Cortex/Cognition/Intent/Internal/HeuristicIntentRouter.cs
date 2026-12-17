using System;
using System.Threading;
using System.Threading.Tasks;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Intent.Internal;

/// <summary>
/// Deterministic heuristic and optional semantic-matcher fallback implementation of <see cref="IVKIntentRouter"/>.
/// Follows AP.01, AP.03, and CS.01.
/// </summary>
internal sealed class HeuristicIntentRouter : IVKIntentRouter
{
    private readonly IVKSemanticTextMatcher? _semanticMatcher;

    public HeuristicIntentRouter(IVKSemanticTextMatcher? semanticMatcher = null)
    {
        _semanticMatcher = semanticMatcher;
    }

    /// <inheritdoc />
    public async Task<VKResult<VKIntentContext>> RouteAsync(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default)
    {
        VKGuard.NotNullOrWhiteSpace(input);
        cancellationToken.ThrowIfCancellationRequested();

        var bestIntent = VKIntent.Chat;
        var maxConfidence = 0.5;

        if (_semanticMatcher is not null)
        {
            var anchors = new (VKIntent Intent, string Text)[]
            {
                (VKIntent.Roleplay, "Roleplay story character scenario immersive"),
                (VKIntent.Consulting, "Advice consulting help explain how to learn"),
                (VKIntent.Task, "Execute run plan do schedule job script"),
                (VKIntent.System, "System configuration admin toggle setting")
            };

            foreach (var anchor in anchors)
            {
                var simScore = await _semanticMatcher
                    .ComputeSimilarityAsync(input, anchor.Text, cancellationToken)
                    .ConfigureAwait(false);

                if (simScore > maxConfidence)
                {
                    maxConfidence = simScore;
                    bestIntent = anchor.Intent;
                }
            }
        }
        else
        {
            static bool Contains(string text, string word) =>
                text.Contains(word, StringComparison.OrdinalIgnoreCase);

            if (Contains(input, "rp") || Contains(input, "story") || Contains(input, "character") || Contains(input, "roleplay"))
            {
                bestIntent = VKIntent.Roleplay;
                maxConfidence = 0.80;
            }
            else if (Contains(input, "advisor") || Contains(input, "help") || Contains(input, "explain") || Contains(input, "how to"))
            {
                bestIntent = VKIntent.Consulting;
                maxConfidence = 0.85;
            }
            else if (Contains(input, "run") || Contains(input, "do") || Contains(input, "task") || Contains(input, "execute") || Contains(input, "plan"))
            {
                bestIntent = VKIntent.Task;
                maxConfidence = 0.90;
            }
            else if (Contains(input, "system") || Contains(input, "admin") || Contains(input, "config") || Contains(input, "setting"))
            {
                bestIntent = VKIntent.System;
                maxConfidence = 0.95;
            }
        }

        return VKResult.Success(new VKIntentContext
        {
            Intent = bestIntent,
            Confidence = maxConfidence,
            ShouldRespond = true,
            RefinedInput = input,
            Source = "Heuristic"
        });
    }

    /// <inheritdoc />
    public async Task<VKResult<TIntent>> RouteAsync<TIntent>(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default) where TIntent : class, new()
    {
        VKGuard.NotNullOrWhiteSpace(input);
        cancellationToken.ThrowIfCancellationRequested();

        if (typeof(TIntent) == typeof(VKIntentContext))
        {
            var result = await RouteAsync(input, args, cancellationToken).ConfigureAwait(false);
            return (VKResult<TIntent>)(object)result;
        }

        return VKResult.Success(new TIntent());
    }

    /// <inheritdoc />
    public Task<VKResult<VKIntentResult<TIntent>>> EvaluateAsync<TIntent>(
        string input,
        VKIntentArgs? args = null,
        CancellationToken cancellationToken = default) where TIntent : class, IVKIntentContract<TIntent>
    {
        VKGuard.NotNullOrWhiteSpace(input);
        cancellationToken.ThrowIfCancellationRequested();

        var value = args?.PreResolvedRoles is { Count: > 0 }
            ? TIntent.Plan.ApplyPreResolvedRoles(TIntent.Default, args.PreResolvedRoles)
            : TIntent.Default;

        return Task.FromResult(VKResult.Success(new VKIntentResult<TIntent>
        {
            Value = value,
            FieldConfidences = new System.Collections.Generic.Dictionary<string, double>(),
            Source = "Heuristic",
            UsedFallback = true,
            ElapsedMs = 0.0
        }));
    }
}
