using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using VK.Blocks.AI.Cortex.TurnOrchestration.Internal;
using VK.Blocks.AI.Psyche;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Feature marker and DI registration for Turn Orchestration slice.
/// </summary>
[VKFeature(typeof(VKAICortexBlock), OptionsType = typeof(VKTurnOrchestrationOptions))]
internal sealed partial class TurnOrchestrationFeature
{
    static partial void RegisterFeatureCustom(IServiceCollection services, VKTurnOrchestrationOptions options)
    {
        services.TryAddSingleton<IVKTurnIdempotencyStore, InMemoryTurnIdempotencyStore>();
        services.TryAddScoped<IVKChatTurnOrchestrator, DefaultChatTurnOrchestrator>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKAgentContextProvider, PsycheAgentContextProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsychePipelineStage, StructuredOutputPrepareStage>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVKPsycheMiddleware, StructuredOutputMaterializeMiddleware>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<VKTurnOrchestrationOptions>, TurnOrchestrationStartupValidator>());
    }
}
