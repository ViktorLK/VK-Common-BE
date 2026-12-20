using AutoFixture;
using AutoFixture.AutoMoq;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.MultiTenancy;
using VK.Blocks.MultiTenancy.EFCore;
using VK.Blocks.Persistence.EFCore;
using Xunit;

namespace VK.Blocks.MultiTenancy.EFCore.UnitTests.Interceptors;

/// <summary>
/// Unit tests for <see cref="VKTenantInterceptor"/>.
/// </summary>
public class VKTenantInterceptorTests
{
    private readonly IFixture _fixture;

    private readonly Mock<IVKTenantProvider> _tenantProviderMock;
    private readonly Mock<IVKTenantContext> _tenantContextMock;
    private readonly Mock<ILogger<VKTenantInterceptor>> _loggerMock;

    private readonly VKTenantInterceptor _sut;

    /// <summary>
    /// Initializes a new instance of the <see cref="VKTenantInterceptorTests"/> class.
    /// </summary>
    public VKTenantInterceptorTests()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _tenantProviderMock = _fixture.Freeze<Mock<IVKTenantProvider>>();
        _tenantContextMock = _fixture.Freeze<Mock<IVKTenantContext>>();
        _loggerMock = _fixture.Freeze<Mock<ILogger<VKTenantInterceptor>>>();
        _sut = new VKTenantInterceptor(_tenantProviderMock.Object, _tenantContextMock.Object, _loggerMock.Object);
    }

    /// <summary>
    /// A test entity that implements <see cref="IVKTenantScoped"/>.
    /// </summary>
    public class TestMultiTenantEntity : IVKTenantScoped
    {
        /// <summary>
        /// Gets or sets the entity identifier.
        /// </summary>
        public int Id { get; set; }

        /// <inheritdoc />
        public VKTenantId TenantId { get; set; }
    }

    /// <summary>
    /// A test database context for multi-tenancy tests.
    /// </summary>
    private sealed class TestDbContext(DbContextOptions<VKTenantInterceptorTests.TestDbContext> options, IVKTenantProvider tenantProvider)
        : VKBaseDbContext(options, tenantProvider)
    {
        /// <summary>
        /// Gets or sets the multi-tenant entities.
        /// </summary>
        public DbSet<TestMultiTenantEntity> Entities { get; set; } = null!;
    }

    /// <summary>
    /// Helper method to create a database context with SQLite in-memory.
    /// </summary>
    private TestDbContext CreateContext()
    {
        var connection = new Microsoft.Data.Sqlite.SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(connection)
            .Options;
        var context = new TestDbContext(options, _tenantProviderMock.Object);

        // Rationale: Ensure the schema is created before running any operations.
        context.Database.EnsureCreated();
        return context;
    }

    /// <summary>
    /// Verifies that <see cref="VKTenantInterceptor.SavingChanges"/> injects the current TenantId when it's missing.
    /// </summary>
    [Fact]
    public void SavingChanges_NewEntityWithoutTenantId_InjectsTenantId()
    {
        // Arrange
        using var context = CreateContext();
        var entity = new TestMultiTenantEntity { Id = 1 };
        context.Entities.Add(entity);
        var tenantId = new VKTenantId(Guid.NewGuid());
        _tenantProviderMock.Setup(x => x.GetCurrentTenantId()).Returns(tenantId);

        var eventData = new DbContextEventData(null!, null!, context);

        // Act
        _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        entity.TenantId.Should().Be(tenantId);
    }

    /// <summary>
    /// Verifies that <see cref="VKTenantInterceptor.SavingChangesAsync"/> injects the current TenantId when it's missing.
    /// </summary>
    [Fact]
    public async Task SavingChangesAsync_NewEntityWithoutTenantId_InjectsTenantId()
    {
        // Arrange
        using var context = CreateContext();
        var entity = new TestMultiTenantEntity { Id = 1 };
        context.Entities.Add(entity);
        var tenantId = new VKTenantId(Guid.NewGuid());
        _tenantProviderMock.Setup(x => x.GetCurrentTenantId()).Returns(tenantId);

        var eventData = new DbContextEventData(null!, null!, context);

        // Act
        await _sut.SavingChangesAsync(eventData, new InterceptionResult<int>());

        // Assert
        entity.TenantId.Should().Be(tenantId);
    }

    /// <summary>
    /// Verifies that <see cref="VKTenantInterceptor.SavingChanges"/> does not overwrite an already set TenantId.
    /// </summary>
    [Fact]
    public void SavingChanges_TenantIdAlreadySet_DoesNotOverwrite()
    {
        // Arrange
        using var context = CreateContext();
        var existingTenantId = new VKTenantId(Guid.NewGuid());
        var entity = new TestMultiTenantEntity { Id = 1, TenantId = existingTenantId };
        context.Entities.Add(entity);
        _tenantProviderMock.Setup(x => x.GetCurrentTenantId()).Returns((VKTenantId?)null);

        var eventData = new DbContextEventData(null!, null!, context);

        // Act
        _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        entity.TenantId.Should().Be(existingTenantId);
    }

    /// <summary>
    /// Verifies that <see cref="VKTenantInterceptor.SavingChanges"/> throws <see cref="InvalidOperationException"/> when the tenant is missing from the provider.
    /// </summary>
    [Fact]
    public void SavingChanges_TenantMissingFromProvider_ThrowsInvalidOperationException()
    {
        // Arrange
        using var context = CreateContext();
        var entity = new TestMultiTenantEntity { Id = 1 };
        context.Entities.Add(entity);
        _tenantProviderMock.Setup(x => x.GetCurrentTenantId()).Returns((VKTenantId?)null);

        var eventData = new DbContextEventData(null!, null!, context);

        // Act
        Action act = () => _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    /// <summary>
    /// Verifies that <see cref="VKTenantInterceptor.SavingChanges"/> returns a valid result even when the context is null.
    /// </summary>
    [Fact]
    public void SavingChanges_NullContext_ReturnsResult()
    {
        // Arrange
        var eventData = new DbContextEventData(null!, null!, null);

        // Act
        var result = _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        result.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that <see cref="VKTenantInterceptor.SavingChanges"/> skips entities that are not in the Added state.
    /// </summary>
    [Fact]
    public void SavingChanges_ModifiedEntity_DoesNotInjectTenantId()
    {
        // Arrange
        using var context = CreateContext();
        var initialTenant = new VKTenantId(Guid.NewGuid());
        var entity = new TestMultiTenantEntity { Id = 1, TenantId = initialTenant };
        context.Entities.Attach(entity);
        context.Entry(entity).State = EntityState.Modified;

        _tenantProviderMock.Setup(x => x.GetCurrentTenantId()).Returns(initialTenant);
        var eventData = new DbContextEventData(null!, null!, context);

        // Act
        _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        entity.TenantId.Should().Be(initialTenant);
    }
}
