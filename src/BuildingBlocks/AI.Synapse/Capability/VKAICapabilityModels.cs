using System;
using System.Collections.Generic;
using VK.Blocks.AI;

namespace VK.Blocks.AI.Synapse;

/// <summary>
/// Request payload for binding or updating a tenant AI capability slot (chat, stt, tts, embedding, image).
/// </summary>
public sealed record VKUpsertAICapabilityBindingRequest
{
    /// <summary>Target Synapse <c>AIConnection</c> ID. When <see langword="null"/>, clears the connection link.</summary>
    public Guid? ConnectionId { get; init; }

    /// <summary>Optional model ID override for this capability slot.</summary>
    public string? ModelId { get; init; }

    /// <summary>Optional default voice name (applicable to TTS).</summary>
    public string? Voice { get; init; }

    /// <summary>Whether this capability slot is enabled. Setting <see langword="false"/> explicitly disables the feature.</summary>
    public bool IsEnabled { get; init; } = true;
}

/// <summary>
/// Runtime availability and effective binding details for a single AI capability slot.
/// </summary>
public sealed record VKAICapabilityStatus
{
    /// <summary>Canonical lowercase capability slot name (e.g. <c>chat</c>, <c>stt</c>, <c>tts</c>).</summary>
    public required string Capability { get; init; }

    /// <summary>Whether the capability is ready to execute requests.</summary>
    public bool Available { get; init; }

    /// <summary>Whether the capability slot is enabled by tenant configuration.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Bound Synapse connection ID, if backed by a tenant database connection.</summary>
    public string? ConnectionId { get; init; }

    /// <summary>Display name of the bound Synapse connection.</summary>
    public string? ConnectionName { get; init; }

    /// <summary>Effective AI provider platform.</summary>
    public VKAIProviderType? Provider { get; init; }

    /// <summary>Effective model identifier for this capability.</summary>
    public string? ModelId { get; init; }

    /// <summary>Effective default voice identifier (applicable to TTS).</summary>
    public string? Voice { get; init; }

    /// <summary>Human-readable explanation when <see cref="Available"/> is <see langword="false"/>.</summary>
    public string? Reason { get; init; }
}

/// <summary>
/// Aggregated runtime capability availability snapshot across all modalities for the active tenant.
/// </summary>
public sealed record VKAICapabilitiesSnapshot
{
    public required VKAICapabilityStatus Chat { get; init; }
    public required VKAICapabilityStatus Stt { get; init; }
    public required VKAICapabilityStatus Tts { get; init; }
    public required VKAICapabilityStatus Embedding { get; init; }
    public required VKAICapabilityStatus Image { get; init; }
    public required IReadOnlyList<VKAICapabilityStatus> All { get; init; }
}

/// <summary>
/// Internal resolution result returned when validating and resolving an active capability before execution.
/// </summary>
public sealed record VKResolvedAICapabilityBinding
{
    public required VKAICapability Capability { get; init; }
    public VKAIProviderType? Provider { get; init; }
    public string? ModelId { get; init; }
    public string? Voice { get; init; }
    public Guid? ConnectionId { get; init; }
}
