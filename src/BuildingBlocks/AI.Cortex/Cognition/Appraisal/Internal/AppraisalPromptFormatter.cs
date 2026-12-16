using System.Globalization;
using System.Security;
using System.Text;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex.Cognition.Appraisal.Internal;

/// <summary>
/// Formats <see cref="VKAppraisal"/> into structured XML instructions for prompt weaving.
/// </summary>
internal static class AppraisalPromptFormatter
{
    public static string Format(VKAppraisal appraisal)
    {
        VKGuard.NotNull(appraisal);

        var sb = new StringBuilder(256);
        sb.AppendLine("<pragmatic_appraisal>");

        if (!string.IsNullOrWhiteSpace(appraisal.Summary))
        {
            sb.Append("  <summary>").Append(Escape(appraisal.Summary)).AppendLine("</summary>");
        }

        if (!string.IsNullOrWhiteSpace(appraisal.PragmaticTone))
        {
            sb.Append("  <pragmatic_tone>").Append(Escape(appraisal.PragmaticTone)).AppendLine("</pragmatic_tone>");
        }

        if (!string.IsNullOrWhiteSpace(appraisal.UnstatedIntent))
        {
            sb.Append("  <unstated_intent>").Append(Escape(appraisal.UnstatedIntent)).AppendLine("</unstated_intent>");
        }

        if (appraisal.AnticipatedOutcomes.Count > 0)
        {
            sb.AppendLine("  <anticipated_outcomes>");
            foreach (var outcome in appraisal.AnticipatedOutcomes)
            {
                sb.Append("    <outcome likelihood=\"").Append(outcome.Likelihood.ToString("F2", CultureInfo.InvariantCulture)).Append("\">")
                  .Append(Escape(outcome.Description))
                  .AppendLine("</outcome>");
            }
            sb.AppendLine("  </anticipated_outcomes>");
        }

        if (appraisal.PotentialRisks.Count > 0)
        {
            sb.AppendLine("  <potential_risks>");
            foreach (var risk in appraisal.PotentialRisks)
            {
                sb.Append("    <risk severity=\"").Append(Escape(risk.Severity)).Append('\"');
                if (!string.IsNullOrWhiteSpace(risk.MitigationHint))
                {
                    sb.Append(" mitigation=\"").Append(Escape(risk.MitigationHint)).Append('\"');
                }
                sb.Append('>').Append(Escape(risk.Description)).AppendLine("</risk>");
            }
            sb.AppendLine("  </potential_risks>");
        }

        sb.Append("</pragmatic_appraisal>");
        return sb.ToString();
    }

    private static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;
}
