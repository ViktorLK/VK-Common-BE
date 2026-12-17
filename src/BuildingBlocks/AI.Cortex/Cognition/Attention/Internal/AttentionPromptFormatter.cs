using System.Globalization;
using System.Security;
using System.Text;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Attention.Internal;

/// <summary>
/// Formats <see cref="VKAttentionFocus"/> into structured XML instructions for prompt weaving.
/// </summary>
internal static class AttentionPromptFormatter
{
    public static string Format(VKAttentionFocus focus)
    {
        VKGuard.NotNull(focus);

        var sb = new StringBuilder(256);
        sb.AppendLine("<attention_focus>");

        if (!string.IsNullOrWhiteSpace(focus.PrimaryConstraint))
        {
            sb.Append("  <primary_constraint>").Append(Escape(focus.PrimaryConstraint)).AppendLine("</primary_constraint>");
        }

        if (focus.MandatoryItems.Count > 0)
        {
            sb.AppendLine("  <mandatory_directives>");
            foreach (var item in focus.MandatoryItems)
            {
                sb.Append("    <directive source=\"").Append(Escape(item.Source)).Append("\">")
                  .Append(Escape(item.Content))
                  .AppendLine("</directive>");
            }
            sb.AppendLine("  </mandatory_directives>");
        }

        if (focus.KeyEntities.Count > 0)
        {
            sb.Append("  <key_entities>").Append(Escape(string.Join(", ", focus.KeyEntities))).AppendLine("</key_entities>");
        }

        if (focus.FocusedItems.Count > 0)
        {
            sb.AppendLine("  <salient_items>");
            foreach (var item in focus.FocusedItems)
            {
                sb.Append("    <item source=\"").Append(Escape(item.Source))
                  .Append("\" score=\"").Append(item.SaliencyScore.ToString("F2", CultureInfo.InvariantCulture)).Append("\">")
                  .Append(Escape(item.Content))
                  .AppendLine("</item>");
            }
            sb.AppendLine("  </salient_items>");
        }

        sb.Append("</attention_focus>");
        return sb.ToString();
    }

    private static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;
}
