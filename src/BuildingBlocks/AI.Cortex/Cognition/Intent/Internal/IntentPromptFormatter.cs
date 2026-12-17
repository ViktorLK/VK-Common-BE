using System.Globalization;
using System.Security;
using System.Text;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Intent.Internal;

/// <summary>
/// Formats <see cref="VKIntentContext"/> into structured XML instructions for prompt weaving.
/// </summary>
internal static class IntentPromptFormatter
{
    public static string Format(VKIntentContext context)
    {
        VKGuard.NotNull(context);

        var sb = new StringBuilder(256);
        sb.AppendLine("<intent_context>");
        sb.Append("  <classification intent=\"").Append(context.Intent)
          .Append("\" confidence=\"").Append(context.Confidence.ToString("F2", CultureInfo.InvariantCulture))
          .Append("\" should_respond=\"").Append(context.ShouldRespond ? "true" : "false")
          .Append('\"');

        if (!string.IsNullOrWhiteSpace(context.Topic))
        {
            sb.Append(" topic=\"").Append(Escape(context.Topic)).Append('\"');
        }

        if (!string.IsNullOrWhiteSpace(context.Urgency))
        {
            sb.Append(" urgency=\"").Append(Escape(context.Urgency)).Append('\"');
        }

        if (!string.IsNullOrWhiteSpace(context.Complexity))
        {
            sb.Append(" complexity=\"").Append(Escape(context.Complexity)).Append('\"');
        }

        sb.AppendLine(" />");

        if (!string.IsNullOrWhiteSpace(context.Emotion))
        {
            sb.Append("  <affect emotion=\"").Append(Escape(context.Emotion)).Append('\"');
            if (context.EmotionIntensity.HasValue)
            {
                sb.Append(" intensity=\"").Append(context.EmotionIntensity.Value.ToString(CultureInfo.InvariantCulture)).Append("/10\"");
            }
            sb.AppendLine(" />");
        }

        if (!string.IsNullOrWhiteSpace(context.QueryCue))
        {
            sb.Append("  <query_cue>").Append(Escape(context.QueryCue)).AppendLine("</query_cue>");
        }

        if (!string.IsNullOrWhiteSpace(context.RefinedInput))
        {
            sb.Append("  <action_cue>").Append(Escape(context.RefinedInput)).AppendLine("</action_cue>");
        }

        sb.Append("</intent_context>");
        return sb.ToString();
    }

    private static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;
}
