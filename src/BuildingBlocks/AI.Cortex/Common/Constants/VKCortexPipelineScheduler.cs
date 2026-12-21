using System.Diagnostics.CodeAnalysis;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Central registry defining the execution topology and scheduling offsets of all AI.Cortex stages and middlewares.
/// Dynamically anchored relative to <see cref="VKPsychePipelineScheduler"/>.
/// Follows AP.01, AP.03, and BB.04.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static constants registry without logic.")]
public static class VKCortexPipelineScheduler
{
    /// <summary>
    /// Parallel group identifiers for AI.Cortex components executing concurrently within Psyche.
    /// </summary>
    public static class ParallelGroups
    {
        /// <summary>
        /// Saliency and Appraisal group (executes Attention filtering and Pragmatic Appraisal concurrently).
        /// </summary>
        public const int CognitionSalienceAndAppraisal = 10;
    }

    /// <summary>
    /// Stages running BEFORE the terminal LLM generation call.
    /// </summary>
    public static class Before
    {
        /// <summary>
        /// Afferent Audio (Speech-to-Text) ingress transcription.
        /// Runs first (Order 50) BEFORE AfferentGuardrails (100), AfferentTokenics (200), and AfferentText (300)
        /// so transcribed audio is validated and processed identically to text input.
        /// </summary>
        public static readonly VKPipelineSchedule AfferentAudio = new(
            Order: 50,
            IsParallel: false,
            ParallelGroup: null,
            Phase: VKPipelinePhase.Before);

        /// <summary>
        /// Pre-LLM Intent triage and emotional sentiment extraction.
        /// Runs immediately after recent conversation history (PsycheEcho) is extracted.
        /// Sequential: downstream knowledge retrieval, attention, and appraisal rely on the intent verdict.
        /// </summary>
        public static readonly VKPipelineSchedule Intent = new(
            Order: VKPsychePipelineScheduler.Before.PsycheEcho.Order + 50,
            IsParallel: false,
            ParallelGroup: null,
            Phase: VKPipelinePhase.Before);

        /// <summary>
        /// Structured output preparation bridge via <see cref="IVKStructuredOutputProcessor"/>.
        /// </summary>
        public static readonly VKPipelineSchedule StructuredOutputPrepare = new(
            Order: VKPsychePipelineScheduler.Before.PsycheEcho.Order + 200,
            IsParallel: false,
            ParallelGroup: null,
            Phase: VKPipelinePhase.Before);

        /// <summary>
        /// Attention Spotlight &amp; Saliency filtering.
        /// Runs after Directives, Persona, Echo, Knowledge, Corpus, and Pattern to isolate mandatory constraints and cull noise.
        /// Concurrently paired with <see cref="Appraisal"/> in parallel group 10.
        /// </summary>
        public static readonly VKPipelineSchedule Attention = new(
            Order: VKPsychePipelineScheduler.Before.PsychePattern.Order + 100,
            IsParallel: true,
            ParallelGroup: ParallelGroups.CognitionSalienceAndAppraisal,
            Phase: VKPipelinePhase.Before);

        /// <summary>
        /// Single-turn pragmatic subtext appraisal and Theory of Mind evaluation.
        /// Concurrently paired with <see cref="Attention"/> in parallel group 10.
        /// </summary>
        public static readonly VKPipelineSchedule Appraisal = new(
            Order: VKPsychePipelineScheduler.Before.PsychePattern.Order + 100,
            IsParallel: true,
            ParallelGroup: ParallelGroups.CognitionSalienceAndAppraisal,
            Phase: VKPipelinePhase.Before);
    }

    /// <summary>
    /// Stages running AFTER the terminal LLM generation call.
    /// </summary>
    public static class After
    {
        /// <summary>
        /// Efferent Audio (Text-to-Speech) synthesis.
        /// Runs AFTER EfferentGuardrails (100) and EfferentText (200) so only sanitized, formatted text is spoken.
        /// </summary>
        public static readonly VKPipelineSchedule EfferentAudio = new(
            Order: 500,
            IsParallel: false,
            ParallelGroup: null,
            Phase: VKPipelinePhase.After);
    }

    /// <summary>
    /// Custom pipeline middlewares order.
    /// </summary>
    public static class Middleware
    {
        /// <summary>
        /// Single-pass structured output materialization order.
        /// </summary>
        public const int StructuredOutputMaterialize = VKPsychePipelineScheduler.Middleware.ResponseMaterialization;
    }
}
