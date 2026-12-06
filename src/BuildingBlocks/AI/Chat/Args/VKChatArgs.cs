namespace VK.Blocks.AI;

/// <summary>
/// Execution arguments for chat operations.
/// Properties (Connection, Sampling, Tools) are automatically generated via SG from <see cref="VKChatOptions"/>.
/// </summary>
public partial record VKChatArgs : IVKAIProviderOptions
{
    /// <summary>
    /// Gets or sets the structured JSON response schema string for native structured output.
    /// Request-only dynamic argument passed during execution.
    /// </summary>
    public string? ResponseSchema { get; init; }

    /// <summary>
    /// Gets or sets the optional TurnId / IdempotencyKey used to establish deterministic request idempotency.
    /// Adheres to FS-06.
    /// </summary>
    public string? TurnId { get; init; }

    /// <summary>
    /// Gets or sets an optional affinity key used for sticky provider/connection routing.
    /// </summary>
    public string? AffinityKey { get; init; }

    /// <summary>
    /// Gets or sets an optional opaque tenant/caller scope key for cache partitioning, quota accounting, and routing.
    /// </summary>
    public VKAIScopeKey? ScopeKey { get; init; }

    /// <summary>
    /// Gets or sets optional correlation tags propagated to routing, telemetry, and cost ledgers.
    /// </summary>
    public VKAICorrelationTags? CorrelationTags { get; init; }

    /// <summary>
    /// Gets or sets the explicit Synapse routing profile name, decoupled from the concrete <c>ModelId</c>.
    /// </summary>
    public string? RoutingProfile { get; init; }

    /// <summary>
    /// Gets or sets pre-estimated prompt input tokens propagated from upstream orchestrators (e.g. <c>AI.Psyche</c>).
    /// </summary>
    public int? EstimatedContextTokens { get; init; }
}
