using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentAudio.Internal;

internal static class EfferentAudioErrors
{
    public static readonly VKError EmptyText = VKError.Validation(
        "Efferent.EfferentAudio.EmptyText",
        "No speakable text remained after speech normalization.");
}
