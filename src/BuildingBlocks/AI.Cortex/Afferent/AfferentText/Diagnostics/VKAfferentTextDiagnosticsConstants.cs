using VK.Blocks.Core.Diagnostics;

namespace VK.Blocks.AI.Cortex;

public static class VKAfferentTextDiagnosticsConstants
{
    public const int TextPipelineStartedEventId = VKCortexDiagnosticOffsets.AfferentText + 1;
    public const int TextPipelineCompletedEventId = VKCortexDiagnosticOffsets.AfferentText + 2;
}
