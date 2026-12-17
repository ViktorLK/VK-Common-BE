using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Diagnostic EventId offsets for the AI.Cortex building block features.
/// Follows BB.04.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Static constants registry without logic.")]
public static class VKCortexDiagnosticOffsets
{
    private const int Base = 2000;

    public const int Core = Base;
    public const int Intent = Base + 100;
    public const int Attention = Base + 200;
    public const int Appraisal = Base + 300;
    public const int AfferentText = Base + 400;
    public const int AfferentAudio = Base + 500;
    public const int AfferentGuardrails = Base + 600;
    public const int AfferentTokenics = Base + 700;
    public const int AfferentSensors = Base + 800;
    public const int Environment = Base + 900;
    public const int Situation = Base + 1000;
    public const int EfferentText = Base + 1100;
    public const int EfferentAudio = Base + 1200;
    public const int EfferentGuardrails = Base + 1300;
    public const int OutputEffects = Base + 1400;
}
