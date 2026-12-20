using Xunit;

namespace VK.Blocks.Testing;

/// <summary>
/// Base class for integration tests running with a class-scoped fixture via xUnit's <see cref="IClassFixture{TFixture}"/>.
/// Handles per-test database reset, data seeding, tenant context, user identity context, event spy reset, and scoped DI isolation.
/// </summary>
/// <typeparam name="TFixture">The fixture type providing test infrastructure.</typeparam>
public abstract class VKIntegrationTestBase<TFixture> : VKCollectionTestBase<TFixture>, IClassFixture<TFixture>
    where TFixture : class, IVKTestFixture
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VKIntegrationTestBase{TFixture}"/> class.
    /// </summary>
    /// <param name="fixture">The shared test fixture.</param>
    protected VKIntegrationTestBase(TFixture fixture) : base(fixture)
    {
    }
}
