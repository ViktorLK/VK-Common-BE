using System.Collections.Generic;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Reflection-free compile-time execution plan generated from a <see cref="VKIntentContractAttribute"/> record.
/// Follows DNA-02 and BASE-03.
/// </summary>
/// <typeparam name="TIntent">The declarative intent contract type.</typeparam>
public interface IVKIntentPlan<TIntent> where TIntent : class, IVKIntentContract<TIntent>
{
    /// <summary>
    /// Gets the ordered closed-set questions declared on <typeparamref name="TIntent"/>.
    /// </summary>
    IReadOnlyList<VKIntentQuestionSpec> Questions { get; }

    /// <summary>
    /// Gets the ordered conditional generators declared on <typeparamref name="TIntent"/>.
    /// </summary>
    IReadOnlyList<VKIntentGenerateSpec> Generators { get; }

    /// <summary>
    /// Gets the pre-built prompt block describing all closed-set questions and choice options.
    /// </summary>
    string DecisionPromptBlock { get; }

    /// <summary>
    /// Gets the pre-built prompt block describing all conditional generative fields.
    /// </summary>
    string GeneratePromptBlock { get; }

    /// <summary>
    /// Reads the <see cref="VKIntentRole.ReplyGate"/> boolean value if declared on <typeparamref name="TIntent"/>.
    /// </summary>
    bool? GetReplyGate(TIntent intent);

    /// <summary>
    /// Reads the <see cref="VKIntentRole.RecallGate"/> boolean value if declared on <typeparamref name="TIntent"/>.
    /// </summary>
    bool? GetRecallGate(TIntent intent);

    /// <summary>
    /// Reads the <see cref="VKIntentRole.ToolGate"/> boolean value if declared on <typeparamref name="TIntent"/>.
    /// </summary>
    bool? GetToolGate(TIntent intent);

    /// <summary>
    /// Reads the <see cref="VKIntentRole.QueryCue"/> value if declared on <typeparamref name="TIntent"/>.
    /// </summary>
    string? GetQueryCue(TIntent intent);

    /// <summary>
    /// Reads the <see cref="VKIntentRole.RoutingProfile"/> value if declared on <typeparamref name="TIntent"/>.
    /// </summary>
    string? GetRoutingProfile(TIntent intent);

    /// <summary>
    /// Evaluates whether the generator for <paramref name="propertyName"/> should execute given <paramref name="current"/>.
    /// </summary>
    bool ShouldRunGenerator(string propertyName, TIntent current);

    /// <summary>
    /// Applies per-field <c>MinConfidence</c> gating, falling back individual low-confidence fields to <see cref="IVKIntentContract{TSelf}.Default"/>.
    /// </summary>
    TIntent ApplyFieldConfidenceFallback(
        TIntent candidate,
        IReadOnlyDictionary<string, double> confidences,
        out bool anyFallbackApplied);

    /// <summary>
    /// Applies deterministic pre-resolved role values (e.g., from Ingress commands) onto <paramref name="current"/>.
    /// </summary>
    TIntent ApplyPreResolvedRoles(
        TIntent current,
        IReadOnlyDictionary<VKIntentRole, object> preResolvedRoles);

    /// <summary>
    /// Merges executed conditional generator fields from <paramref name="generated"/> onto <paramref name="decisions"/>.
    /// </summary>
    TIntent MergeGeneratedFields(
        TIntent decisions,
        TIntent generated,
        global::System.Collections.Generic.IReadOnlySet<string> executedGenerators);

    /// <summary>
    /// Applies evaluated native <see cref="VKDecisionAnswer"/> values onto <paramref name="current"/>
    /// and populates <paramref name="confidences"/> without reflection.
    /// </summary>
    TIntent ApplyDecisionAnswers(
        TIntent current,
        IReadOnlyDictionary<string, VKDecisionAnswer> answers,
        IDictionary<string, double> confidences);
}
