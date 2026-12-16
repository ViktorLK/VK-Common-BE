namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Compile-time contract interface implemented by declarative intent triage records
/// decorated with <see cref="VKIntentContractAttribute"/>.
/// Follows BASE-01 and DNA-02.
/// </summary>
/// <typeparam name="TSelf">The concrete <c>sealed partial record</c> contract type.</typeparam>
public interface IVKIntentContract<TSelf> where TSelf : class, IVKIntentContract<TSelf>
{
    /// <summary>
    /// Gets the fail-open default instance used when a field or evaluation falls back.
    /// </summary>
    static abstract TSelf Default { get; }

    /// <summary>
    /// Gets the source-generated reflection-free execution plan for <typeparamref name="TSelf"/>.
    /// </summary>
    static abstract IVKIntentPlan<TSelf> Plan { get; }
}
