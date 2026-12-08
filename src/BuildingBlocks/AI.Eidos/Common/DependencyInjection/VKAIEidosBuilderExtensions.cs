using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Eidos;

/// <summary>
/// Explicit deterministic override extensions for customizing <see cref="VKAIEidosBlock"/> registrations ([AP.06], [ARCH-05]).
/// </summary>
public static partial class VKAIEidosBuilderExtensions
{
    public static IVKAIEidosBuilder OverrideSchemaFactory<TFactory>(this IVKAIEidosBuilder builder)
        where TFactory : class, IVKSchemaFactory
        => OverrideSingleton<IVKSchemaFactory, TFactory>(builder);

    public static IVKAIEidosBuilder OverrideSchemaResolver<TResolver>(this IVKAIEidosBuilder builder)
        where TResolver : class, IVKSchemaResolver
        => OverrideSingleton<IVKSchemaResolver, TResolver>(builder);

    public static IVKAIEidosBuilder OverrideContractNegotiator<TNegotiator>(this IVKAIEidosBuilder builder)
        where TNegotiator : class, IVKContractNegotiator
        => OverrideSingleton<IVKContractNegotiator, TNegotiator>(builder);

    public static IVKAIEidosBuilder OverrideContractProjector<TProjector>(this IVKAIEidosBuilder builder)
        where TProjector : class, IVKContractProjector
        => OverrideSingleton<IVKContractProjector, TProjector>(builder);

    public static IVKAIEidosBuilder OverrideExpressionModeProjector<TProjector>(
        this IVKAIEidosBuilder builder,
        VKAIEidosExpressionMode mode)
        where TProjector : class, IVKExpressionModeProjector
    {
        VKGuard.NotNull(builder);

        for (int i = builder.Services.Count - 1; i >= 0; i--)
        {
            var descriptor = builder.Services[i];
            if (descriptor.IsKeyedService &&
                descriptor.ServiceType == typeof(IVKExpressionModeProjector) &&
                Equals(descriptor.ServiceKey, mode))
            {
                builder.Services.RemoveAt(i);
            }
        }

        builder.Services.Add(ServiceDescriptor.KeyedSingleton<IVKExpressionModeProjector, TProjector>(mode));
        return builder;
    }

    public static IVKAIEidosBuilder OverrideProviderCapabilityDetector<TDetector>(this IVKAIEidosBuilder builder)
        where TDetector : class, IVKProviderCapabilityDetector
        => OverrideSingleton<IVKProviderCapabilityDetector, TDetector>(builder);

    public static IVKAIEidosBuilder OverrideMaterializationValidator<TValidator>(this IVKAIEidosBuilder builder)
        where TValidator : class, IVKMaterializationValidator
        => OverrideSingleton<IVKMaterializationValidator, TValidator>(builder);

    public static IVKAIEidosBuilder OverrideMaterializationBinder<TBinder>(this IVKAIEidosBuilder builder)
        where TBinder : class, IVKMaterializationBinder
        => OverrideSingleton<IVKMaterializationBinder, TBinder>(builder);

    public static IVKAIEidosBuilder OverrideStreamingParser<TParser>(this IVKAIEidosBuilder builder)
        where TParser : class, IVKStreamingParser
        => OverrideSingleton<IVKStreamingParser, TParser>(builder);

    private static IVKAIEidosBuilder OverrideSingleton<TService, TImplementation>(IVKAIEidosBuilder builder)
        where TService : class
        where TImplementation : class, TService
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<TService, TImplementation>());
        return builder;
    }
}
