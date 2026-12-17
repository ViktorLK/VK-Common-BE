using System;

namespace VK.Blocks.AI.Cortex;

/// <summary>
/// Marks a <c>sealed partial record</c> implementing <see cref="IVKIntentContract{TSelf}"/>
/// for compile-time <see cref="IVKIntentPlan{TIntent}"/> generation.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class VKIntentContractAttribute : Attribute
{
}
