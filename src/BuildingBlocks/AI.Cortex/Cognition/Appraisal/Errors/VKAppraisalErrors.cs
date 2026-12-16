using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Domain and operational errors for the Cognition/Appraisal feature slice.
/// Follows CS.01.
/// </summary>
public static class VKAppraisalErrors
{
    public static readonly VKError InputRequired =
        VKError.Validation("Cortex.Appraisal.InputRequired", "User input cannot be null or whitespace.");

    public static readonly VKError EvaluationFailed =
        VKError.Failure("Cortex.Appraisal.EvaluationFailed", "Failed to evaluate pragmatic appraisal.");

    public static readonly VKError Timeout =
        VKError.Failure("Cortex.Appraisal.Timeout", "Pragmatic appraisal exceeded the configured SLA timeout.");
}
