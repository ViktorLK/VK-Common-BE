using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentTokenics.Internal;

internal static class AfferentTokenicsErrors
{
    public static readonly VKError CharacterLimitExceeded = VKError.Validation(
        "AI.Afferent.AfferentTokenics.CharacterLimitExceeded",
        "The provided input character length exceeds the maximum allowed limit.");

    public static readonly VKError CountingFailed = VKError.Failure(
        "AI.Afferent.AfferentTokenics.CountingFailed",
        "Failed to count tokens for the provided input.");

    public static readonly VKError BudgetExceeded = VKError.Forbidden(
        "AI.Afferent.AfferentTokenics.BudgetExceeded",
        "The provided input token count exceeds the maximum allowed budget.");
}
