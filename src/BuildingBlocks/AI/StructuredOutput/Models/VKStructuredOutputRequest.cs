using System;
using VK.Blocks.Core;

namespace VK.Blocks.AI;

/// <summary>
/// Consumer-intent request describing a desired structured output shape or registered contract.
/// Follows [AP.01] and [AP.03].
/// </summary>
public sealed record VKStructuredOutputRequest
{
    public Type? TargetType { get; init; }
    public string? ContractName { get; init; }
    public string? ContractVersion { get; init; }
    public VKStructuredOutputMode? PreferredMode { get; init; }
    /// <summary>
    /// Optional delegate extracting clean natural-language prose from a materialized structured model
    /// when the target type cannot implement <see cref="IVKNaturalLanguageContent"/> (e.g., dynamic <c>JsonElement</c> schemas).
    /// </summary>
    public Func<object, string?>? NaturalLanguageExtractor { get; init; }

    public static VKStructuredOutputRequest ForType<T>(
        string? contractName = null,
        string? contractVersion = null,
        VKStructuredOutputMode? preferredMode = null) where T : class
        => new()
        {
            TargetType = typeof(T),
            ContractName = contractName,
            ContractVersion = contractVersion,
            PreferredMode = preferredMode
        };

    public static VKStructuredOutputRequest ForType(
        Type targetType,
        string? contractName = null,
        string? contractVersion = null,
        VKStructuredOutputMode? preferredMode = null)
    {
        VKGuard.NotNull(targetType);
        return new()
        {
            TargetType = targetType,
            ContractName = contractName,
            ContractVersion = contractVersion,
            PreferredMode = preferredMode
        };
    }

    public static VKStructuredOutputRequest ForContract(
        string contractName,
        string? contractVersion = null,
        Type? targetType = null,
        VKStructuredOutputMode? preferredMode = null)
    {
        VKGuard.NotNullOrWhiteSpace(contractName);
        return new()
        {
            ContractName = contractName,
            ContractVersion = contractVersion,
            TargetType = targetType,
            PreferredMode = preferredMode
        };
    }
}
