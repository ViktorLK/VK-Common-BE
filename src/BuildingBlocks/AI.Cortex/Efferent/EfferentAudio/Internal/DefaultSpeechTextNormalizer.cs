using System.Text.RegularExpressions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.EfferentAudio.Internal;

/// <summary>
/// Default compiled-regex implementation of <see cref="IVKSpeechTextNormalizer"/>.
/// Removes non-spoken syntax (fenced code blocks, URLs, Markdown formatting, optional stage directions)
/// so TTS engines synthesize natural speech without reading markup symbols aloud.
/// </summary>
internal sealed partial class DefaultSpeechTextNormalizer : IVKSpeechTextNormalizer
{
    [GeneratedRegex(@"```[\s\S]*?```", RegexOptions.Compiled)]
    private static partial Regex FencedCodeBlockRegex();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownImageRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex UrlRegex();

    [GeneratedRegex(@"`([^`]+)`", RegexOptions.Compiled)]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"(?m)^\s{0,3}(?:#{1,6}\s+|>\s*|[-*+]\s+|\d+\.\s+)", RegexOptions.Compiled)]
    private static partial Regex BlockPrefixRegex();

    [GeneratedRegex(@"(\*{1,3}|_{1,3}|~~)(.+?)\1", RegexOptions.Compiled)]
    private static partial Regex EmphasisRegex();

    [GeneratedRegex(@"(?:(?<!\*)\*[^*\r\n]{1,60}\*(?!\*)|\[[^\[\]\r\n]{1,60}\]|\([^()\r\n]{1,60}\)|（[^（）\r\n]{1,60}）)", RegexOptions.Compiled)]
    private static partial Regex StageDirectionRegex();

    [GeneratedRegex(@"[ \t]{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"\r?\n{3,}", RegexOptions.Compiled)]
    private static partial Regex MultiNewlineRegex();

    public string Normalize(string rawText, VKEfferentAudioOptions options)
    {
        VKGuard.NotNull(options);

        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        var text = rawText;

        if (options.StripCodeBlocks)
        {
            text = FencedCodeBlockRegex().Replace(text, " ");
        }

        if (options.StripMarkdown)
        {
            text = MarkdownImageRegex().Replace(text, "$1");
            text = MarkdownLinkRegex().Replace(text, "$1");
        }

        if (options.StripUrls)
        {
            text = UrlRegex().Replace(text, " ");
        }

        if (options.StripStageDirections)
        {
            text = StageDirectionRegex().Replace(text, " ");
        }

        if (options.StripMarkdown)
        {
            text = InlineCodeRegex().Replace(text, "$1");
            text = BlockPrefixRegex().Replace(text, string.Empty);
            text = EmphasisRegex().Replace(text, "$2");
        }

        text = MultiSpaceRegex().Replace(text, " ");
        text = MultiNewlineRegex().Replace(text, "\n");

        return text.Trim();
    }
}
