using System;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos.Negotiation.Internal;

/// <summary>
/// Thin mode router resolving keyed <see cref="IVKExpressionModeProjector"/> strategies.
/// </summary>
internal sealed class DefaultContractProjector(
    IServiceProvider serviceProvider) : IVKContractProjector
{
    private readonly IServiceProvider _serviceProvider = VKGuard.NotNull(serviceProvider);

    public VKResult<VKNegotiationProjection> Project(
        VKChatArgs chatArgs,
        VKAIEidosResponseContract contract,
        VKAIEidosExpressionMode mode)
    {
        VKGuard.NotNull(chatArgs);
        VKGuard.NotNull(contract);

        // [CS.07] Optional keyed strategy; unregistered mode (e.g., optional PromptJson feature not enabled) fails explicitly.
        var projector = _serviceProvider.GetKeyedService<IVKExpressionModeProjector>(mode);
        if (projector is null)
        {
            return VKResult.Failure<VKNegotiationProjection>(
                VKAIEidosErrors.Negotiation.ProjectionModeNotSupported(mode));
        }

        return VKResult.Success(projector.Project(chatArgs, contract));
    }
}
