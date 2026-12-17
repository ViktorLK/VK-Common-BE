using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.AfferentText.Internal;

internal static class AfferentTextErrors
{
    public static readonly VKError InputTooLong = VKError.Validation(
        "Afferent.AfferentText.InputTooLong",
        "The provided text input exceeds the maximum allowed length.");

    public static readonly VKError NormalizationFailed = VKError.Failure(
        "Afferent.AfferentText.NormalizationFailed",
        "Failed to normalize the text input.");
}
