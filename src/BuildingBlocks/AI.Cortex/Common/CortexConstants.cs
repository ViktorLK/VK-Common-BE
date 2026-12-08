using System;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Architectural and operational constants for AI.Cortex building block.
/// Follows [BB.04] and [AP.01].
/// </summary>
public static class CortexConstants
{
    public static class Resilience
    {
        public const string ChatCompletionProfile = "AI.Cortex.ChatCompletion";
        public const string FastToolCallProfile = "AI.Cortex.FastToolCall";

        public static readonly TimeSpan DefaultChatTimeout = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan DefaultFastToolTimeout = TimeSpan.FromSeconds(10);
    }

    public static class Session
    {
        public static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromMinutes(30);
        public const bool DefaultEnableCrossDayBoundary = true;
    }
}
