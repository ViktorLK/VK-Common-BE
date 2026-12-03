namespace VK.Blocks.Core.Diagnostics;

/// <summary>
/// Global registry for EventId block bases across the entire VK.Blocks ecosystem.
/// Prevents inter-block EventId collisions while allowing each building block to manage its own feature offsets.
/// Follows BB.04 and ARCH-01.
/// </summary>
public static class VKDiagnosticOffsets
{
    // ==========================================
    // Core & Foundation Blocks (10000 - 49999)
    // ==========================================
    public const int Web = 10000;
    public const int Persistence = 30000;
    public const int VectorStore = 40000;

    // ==========================================
    // AI Blocks (50000 - 99999)
    // ==========================================
    public const int AI = 50000;
    public const int AI_Afferent = 60000;
    public const int AI_Psyche = 70000;
    public const int AI_Cognitive = 90000;
}
