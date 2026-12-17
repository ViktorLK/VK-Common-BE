using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.Core;

namespace VK.Blocks.AI.Vestige;

/// <summary>
/// Modular feature registration and explicit deterministic override extensions for <see cref="VKAIVestigeBlock"/> ([BB.06], [AP.06], [ARCH-05]).
/// </summary>
public static class VKAIVestigeBuilderExtensions
{
    public static IVKAIVestigeBuilder AddCapture(
        this IVKAIVestigeBuilder builder,
        Func<VKAICaptureOptions, VKAICaptureOptions>? configure = null)
        => CaptureFeature.Register(builder, configure);

    public static IVKAIVestigeBuilder AddLevels(
        this IVKAIVestigeBuilder builder,
        Func<VKAILevelsOptions, VKAILevelsOptions>? configure = null)
        => LevelsFeature.Register(builder, configure);

    public static IVKAIVestigeBuilder AddQuery(
        this IVKAIVestigeBuilder builder,
        Func<VKAIQueryOptions, VKAIQueryOptions>? configure = null)
        => QueryFeature.Register(builder, configure);

    public static IVKAIVestigeBuilder AddRedaction(
        this IVKAIVestigeBuilder builder,
        Func<VKAIRedactionOptions, VKAIRedactionOptions>? configure = null)
        => RedactionFeature.Register(builder, configure);

    public static IVKAIVestigeBuilder AddRetention(
        this IVKAIVestigeBuilder builder,
        Func<VKAIRetentionOptions, VKAIRetentionOptions>? configure = null)
        => RetentionFeature.Register(builder, configure);

    public static IVKAIVestigeBuilder AddVKAIVestigeDefaultFeatures(this IVKAIVestigeBuilder builder)
    {
        VKGuard.NotNull(builder);
        return builder
            .AddCapture()
            .AddLevels()
            .AddRedaction()
            .AddRetention()
            .AddQuery();
    }

    public static IVKAIVestigeBuilder OverrideAuditWriter<TWriter>(this IVKAIVestigeBuilder builder)
        where TWriter : class, IVKAIAuditWriter
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<IVKAIAuditWriter, TWriter>());
        return builder;
    }

    public static IVKAIVestigeBuilder OverrideAuditReader<TReader>(this IVKAIVestigeBuilder builder)
        where TReader : class, IVKAIAuditReader
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<IVKAIAuditReader, TReader>());
        return builder;
    }

    public static IVKAIVestigeBuilder OverrideAuditLevelResolver<TResolver>(this IVKAIVestigeBuilder builder)
        where TResolver : class, IVKAIAuditLevelResolver
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<IVKAIAuditLevelResolver, TResolver>());
        return builder;
    }

    public static IVKAIVestigeBuilder OverrideAuditRedactor<TRedactor>(this IVKAIVestigeBuilder builder)
        where TRedactor : class, IVKAIAuditRedactor
    {
        VKGuard.NotNull(builder);
        builder.Services.Replace(ServiceDescriptor.Singleton<IVKAIAuditRedactor, TRedactor>());
        return builder;
    }
}
