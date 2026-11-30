using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Materialization.Internal;

internal sealed class DefaultMaterializationRetryPolicy(
    IVKMaterializationRepairService repairService) : IVKMaterializationRetryPolicy // [AP.01]
{
    private readonly IVKMaterializationRepairService _repairService = VKGuard.NotNull(repairService);

    public VKMaterializationRetryDecision Evaluate(
        int currentAttempt,
        VKMaterializationValidationResult validationResult,
        VKAIEidosSchema schema,
        VKAIEidosExpressionMode currentMode,
        VKMaterializationOptions options)
    {
        VKGuard.NotNull(validationResult);
        VKGuard.NotNull(schema);
        VKGuard.NotNull(options);

        if (validationResult.IsValid)
        {
            return new VKMaterializationRetryDecision
            {
                Action = VKMaterializationRetryAction.None,
                TargetMode = currentMode
            };
        }

        // Advisory corrective prompt for explicit upstream caller retry (never triggers implicit LLM calls in AI.Eidos).
        if (options.EnableAutoRepair && currentAttempt < options.MaxRepairAttempts)
        {
            var correctivePrompt = _repairService.BuildRepairPrompt(validationResult, schema, currentAttempt);
            return new VKMaterializationRetryDecision
            {
                Action = VKMaterializationRetryAction.PromptSelfHealing,
                TargetMode = currentMode,
                CorrectivePrompt = correctivePrompt,
                Reason = $"Advisory repair prompt generated for attempt {currentAttempt + 1} of {options.MaxRepairAttempts}."
            };
        }

        return new VKMaterializationRetryDecision
        {
            Action = VKMaterializationRetryAction.Abort,
            TargetMode = currentMode,
            Reason = "Validation failed; no further repair attempts configured."
        };
    }
}
