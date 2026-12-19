using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.Testing;

/// <summary>
/// Base class for tests that belong to a shared xUnit collection (<see cref="ICollectionFixture{TFixture}"/>).
/// Handles automatic per-test database reset, seeding, and ambient context isolation.
/// Manages an isolated <see cref="AsyncServiceScope"/> per test execution to prevent cross-test state leakage.
/// </summary>
/// <typeparam name="TFixture">The shared collection fixture type.</typeparam>
public abstract class VKCollectionTestBase<TFixture> : IAsyncLifetime
    where TFixture : class, IVKTestFixture
{
    private AsyncServiceScope _testScope;

    /// <summary>
    /// Gets the shared test fixture instance from the collection.
    /// </summary>
    protected TFixture Fixture { get; }

    /// <summary>
    /// Gets the per-test scoped service provider.
    /// </summary>
    protected IServiceProvider Services => _testScope.ServiceProvider ?? Fixture.Services;

    /// <summary>
    /// Gets the root service provider from the fixture.
    /// </summary>
    protected IServiceProvider RootServices => Fixture.Services;

    /// <summary>
    /// Initializes a new instance of the <see cref="VKCollectionTestBase{TFixture}"/> class.
    /// </summary>
    /// <param name="fixture">The collection-level fixture instance injected by xUnit.</param>
    protected VKCollectionTestBase(TFixture fixture)
    {
        Fixture = fixture;
    }

    /// <summary>
    /// Resolves a required service from the current test's scoped service provider.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The resolved service instance.</returns>
    protected TService GetRequiredService<TService>() where TService : notnull
    {
        return Services.GetRequiredService<TService>();
    }

    /// <summary>
    /// Resolves an optional service from the current test's scoped service provider.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <returns>The resolved service instance or null.</returns>
    protected TService? GetService<TService>() where TService : class
    {
        return Services.GetService<TService>();
    }

    /// <summary>
    /// Creates a new service scope from the root fixture service provider.
    /// </summary>
    /// <returns>The created service scope.</returns>
    protected IServiceScope CreateScope()
    {
        return Fixture.Services.CreateScope();
    }

    /// <summary>
    /// Sets the ambient TenantId for the scope of the returned disposable.
    /// </summary>
    /// <param name="tenantId">The tenant identifier string or Guid.</param>
    /// <returns>A disposable that reverts the tenant coordinate on disposal.</returns>
    protected IDisposable WithTenant(string tenantId) => VKTestIdentityContext.SetTenant(VKTenantId.FromNullable(tenantId));

    /// <summary>
    /// Sets the ambient TenantId for the scope of the returned disposable.
    /// </summary>
    /// <param name="tenantId">The strongly-typed tenant identifier.</param>
    /// <returns>A disposable that reverts the tenant coordinate on disposal.</returns>
    protected IDisposable WithTenant(VKTenantId tenantId) => VKTestIdentityContext.SetTenant(tenantId);

    /// <summary>
    /// Sets the ambient UserId for the scope of the returned disposable.
    /// </summary>
    /// <param name="userId">The user identifier string or Guid.</param>
    /// <returns>A disposable that reverts the user coordinate on disposal.</returns>
    protected IDisposable WithUser(string userId) => VKTestIdentityContext.SetUser(VKUserId.FromNullable(userId));

    /// <summary>
    /// Sets the ambient UserId for the scope of the returned disposable.
    /// </summary>
    /// <param name="userId">The strongly-typed user identifier.</param>
    /// <returns>A disposable that reverts the user coordinate on disposal.</returns>
    protected IDisposable WithUser(VKUserId userId) => VKTestIdentityContext.SetUser(userId);

    /// <summary>
    /// Per-test initialization. Resets DB, sets up isolated service scope, and executes registered seeders if supported.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    public virtual async Task InitializeAsync()
    {
        VKTestIdentityContext.Reset();

        var eventSpy = Fixture.Services.GetService<VKEventSpy>();
        eventSpy?.Reset();

        if (Fixture is IVKDatabaseReset reset)
        {
            await reset.ResetAsync().ConfigureAwait(false);
        }

        var seeders = GetSeeders();
        foreach (var seeder in seeders.OrderBy(s => s.Order))
        {
            await seeder.SeedAsync(Fixture.Services).ConfigureAwait(false);
        }

        _testScope = Fixture.Services.CreateAsyncScope();
    }

    /// <summary>
    /// Per-test disposal. Disposes the test service scope and cleans up ambient context.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    public virtual async Task DisposeAsync()
    {
        VKTestIdentityContext.Reset();
        await _testScope.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Override to provide test-specific data seeders.
    /// </summary>
    /// <returns>An enumerable of data seeders.</returns>
    protected virtual IEnumerable<IVKTestDataSeeder> GetSeeders() => [];
}
