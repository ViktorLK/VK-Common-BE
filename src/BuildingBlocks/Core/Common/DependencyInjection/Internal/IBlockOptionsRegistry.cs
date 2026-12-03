using System.Diagnostics.CodeAnalysis;

namespace VK.Blocks.Core.DependencyInjection.Internal;

/// <summary>
/// Non-constrained lookup contract for retrieving pre-bound options instances from
/// <see cref="BlockOptionsRegistry{TOptions}"/> during the DI configuration phase without reflection.
/// </summary>
/// <typeparam name="TOptions">The options type.</typeparam>
internal interface IBlockOptionsRegistry<TOptions> where TOptions : class
{
    bool TryGet(string name, [NotNullWhen(true)] out TOptions? options);
}
