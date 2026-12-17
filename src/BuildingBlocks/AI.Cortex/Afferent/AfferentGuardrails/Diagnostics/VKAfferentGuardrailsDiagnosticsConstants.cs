using VK.Blocks.Core.Diagnostics;

namespace VK.Blocks.AI.Cortex;

public static class VKAfferentGuardrailsDiagnosticsConstants
{
    public const int GuardrailsPipelineStartedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 1;
    public const int GuardrailsPipelineCompletedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 2;
    public const int GuardrailsViolationDetectedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 3;
    public const int ContentModerationCheckFailedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 4;
    public const int InjectionDetectionFailedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 5;
    public const int PrivacyFilteringFailedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 6;
    public const int UserInputModifiedEventId = VKCortexDiagnosticOffsets.AfferentGuardrails + 7;
}
