using Microsoft.Extensions.Logging;
using VK.Blocks.AI.Psyche.EFCore.Echo.Internal;
using VK.Blocks.AI.Psyche.EFCore.UnitTests.Fixtures;
using VK.Blocks.Persistence;
using VK.Blocks.Testing.EntityFramework;
using VK.Blocks.Testing.EntityFramework.Sqlite;

namespace VK.Blocks.AI.Psyche.EFCore.UnitTests.Echo;

/// <summary>
/// Unit and integration tests for <see cref="EchoStore"/>.
/// Leverages <see cref="VKEfCoreFixture{TDbContext}"/> and <see cref="VKSqliteDatabaseProvider"/> from Testing tools.
/// Follows AP.01, CS.01, CS.03, and DL.01 rules.
/// </summary>
public sealed class EchoStoreTests : VKUnitTestBase, IAsyncLifetime
{
    private readonly VKEfCoreFixture<TestPsycheDbContext> _fixture;
    private TestPsycheDbContext _dbContext = null!;
    private readonly Mock<IVKEntityRepository<VKPsycheEchoEntity>> _repositoryMock = new();
    private readonly Mock<IVKUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ILogger<EchoStore>> _loggerMock = new();

    public EchoStoreTests()
    {
#pragma warning disable CA2000 // Ownership of VKSqliteDatabaseProvider is transferred to and managed by VKEfCoreFixture
        _fixture = new VKEfCoreFixture<TestPsycheDbContext>(new VKSqliteDatabaseProvider());
#pragma warning restore CA2000
    }

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _dbContext = _fixture.CreateDbContext();
    }

    public async Task DisposeAsync()
    {
        if (_dbContext is not null)
        {
            await _dbContext.DisposeAsync();
        }
        await _fixture.DisposeAsync();
    }

    private EchoStore CreateStore(TestPsycheDbContext? context = null)
    {
        return new EchoStore(
            context ?? _dbContext,
            _repositoryMock.Object,
            _unitOfWorkMock.Object,
            TimeProvider.System,
            _loggerMock.Object);
    }

    [Fact]
    // [DL.01] Method_Scenario_Expected naming convention
    public void Constructor_WhenArgumentIsNull_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new EchoStore(null!, _repositoryMock.Object, _unitOfWorkMock.Object, TimeProvider.System, _loggerMock.Object));
        Assert.Throws<ArgumentNullException>(() => new EchoStore(_dbContext, null!, _unitOfWorkMock.Object, TimeProvider.System, _loggerMock.Object));
        Assert.Throws<ArgumentNullException>(() => new EchoStore(_dbContext, _repositoryMock.Object, null!, TimeProvider.System, _loggerMock.Object));
        Assert.Throws<ArgumentNullException>(() => new EchoStore(_dbContext, _repositoryMock.Object, _unitOfWorkMock.Object, null!, _loggerMock.Object));
        Assert.Throws<ArgumentNullException>(() => new EchoStore(_dbContext, _repositoryMock.Object, _unitOfWorkMock.Object, TimeProvider.System, null!));
    }

    [Fact]
    public async Task GetMetadataAsync_WhenSessionIdIsEmpty_ThrowsArgumentException()
    {
        // Arrange
        var store = CreateStore();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => store.GetMetadataAsync(VKSessionId.Empty));
    }

    [Fact]
    public async Task GetMetadataAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var store = CreateStore();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => store.GetMetadataAsync(new VKSessionId(Guid.NewGuid()), cts.Token));
    }

    [Fact]
    public async Task GetMetadataAsync_WhenHistoryExists_ReturnsOrderedMetadata()
    {
        // Arrange
        var store = CreateStore();
        var sessionId = new VKSessionId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        var echo1 = new VKPsycheEchoEntity
        {
            Id = new VKEchoId(Guid.NewGuid()),
            SessionId = sessionId,
            Role = VKChatRole.User,
            Content = "First message",
            TokenCount = 10,
            CreatedAt = now.AddMinutes(-5)
        };
        var echo2 = new VKPsycheEchoEntity
        {
            Id = new VKEchoId(Guid.NewGuid()),
            SessionId = sessionId,
            Role = VKChatRole.Assistant,
            Content = "Second message",
            TokenCount = 15,
            CreatedAt = now.AddMinutes(-2)
        };
        var otherEcho = new VKPsycheEchoEntity
        {
            Id = new VKEchoId(Guid.NewGuid()),
            SessionId = new VKSessionId(Guid.NewGuid()),
            Role = VKChatRole.User,
            Content = "Other session",
            TokenCount = 5,
            CreatedAt = now
        };

        _dbContext.Echoes.AddRange(echo2, echo1, otherEcho);
        await _dbContext.SaveChangesAsync();

        // Act
        var result = await store.GetMetadataAsync(sessionId);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().HaveCount(2);

        var list = result.Value.ToList();
        list[0].Id.Should().Be(echo1.Id);
        list[0].TokenCount.Should().Be(10);
        list[1].Id.Should().Be(echo2.Id);
        list[1].TokenCount.Should().Be(15);
    }

    [Fact]
    public async Task GetMetadataAsync_WhenNoHistoryExists_ReturnsEmptyCollection()
    {
        // Arrange
        var store = CreateStore();
        var sessionId = new VKSessionId(Guid.NewGuid());

        // Act
        var result = await store.GetMetadataAsync(sessionId);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMetadataAsync_WhenDbContextFails_ReturnsExecutionFailedFailure()
    {
        // Arrange
        var brokenContext = _fixture.CreateDbContext();
        await brokenContext.DisposeAsync(); // Force failure by disposing context early
        var store = CreateStore(brokenContext);

        // Act
        var result = await store.GetMetadataAsync(new VKSessionId(Guid.NewGuid()));

        // Assert
        result.Should().BeFailure(VKPersistenceErrors.Database.ExecutionFailed);
    }

    [Fact]
    public async Task GetTracesByIdsAsync_WhenIdsEmpty_ReturnsSuccessWithEmptyCollection()
    {
        // Arrange
        var store = CreateStore();

        // Act
        var result = await store.GetTracesByIdsAsync([]);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task GetTracesByIdsAsync_WhenIdsNull_ThrowsArgumentNullException()
    {
        // Arrange
        var store = CreateStore();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => store.GetTracesByIdsAsync(null!));
    }

    [Fact]
    public async Task GetTracesByIdsAsync_WhenMatchingTracesFound_MapsAndReturnsDomainTraces()
    {
        // Arrange
        var store = CreateStore();
        var id1 = new VKEchoId(Guid.NewGuid());
        var id2 = new VKEchoId(Guid.NewGuid());
        var sessionId = new VKSessionId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        var entities = new List<VKPsycheEchoEntity>
        {
            new()
            {
                Id = id1,
                SessionId = sessionId,
                Role = VKChatRole.User,
                Content = "Content 1",
                TokenCount = 8,
                CreatedAt = now
            },
            new()
            {
                Id = id2,
                SessionId = sessionId,
                Role = VKChatRole.Assistant,
                Content = "Content 2",
                TokenCount = 12,
                CreatedAt = now.AddSeconds(1)
            }
        };

        _repositoryMock
            .Setup(r => r.GetListAsync(
                It.IsAny<System.Linq.Expressions.Expression<Func<VKPsycheEchoEntity, bool>>>(),
                It.IsAny<Func<IQueryable<VKPsycheEchoEntity>, IQueryable<VKPsycheEchoEntity>>?>(),
                It.IsAny<VKQueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(entities);

        // Act
        var result = await store.GetTracesByIdsAsync([id1, id2]);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().HaveCount(2);
        result.Value.Select(t => t.Id).Should().Contain([id1, id2]);
        result.Value.First(t => t.Id == id1).Content.Should().Be("Content 1");
    }

    [Fact]
    public async Task GetTracesByIdsAsync_WhenRepositoryThrows_ReturnsExecutionFailedFailure()
    {
        // Arrange
        var store = CreateStore();
        _repositoryMock
            .Setup(r => r.GetListAsync(
                It.IsAny<System.Linq.Expressions.Expression<Func<VKPsycheEchoEntity, bool>>>(),
                It.IsAny<Func<IQueryable<VKPsycheEchoEntity>, IQueryable<VKPsycheEchoEntity>>?>(),
                It.IsAny<VKQueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB error"));

        // Act
        var result = await store.GetTracesByIdsAsync([new VKEchoId(Guid.NewGuid())]);

        // Assert
        result.Should().BeFailure(VKPersistenceErrors.Database.ExecutionFailed);
    }

    [Fact]
    public async Task GetHistoryAsync_WhenHistoryExists_ReturnsMappedDomainTraces()
    {
        // Arrange
        var store = CreateStore();
        var sessionId = new VKSessionId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        var echo = new VKPsycheEchoEntity
        {
            Id = new VKEchoId(Guid.NewGuid()),
            SessionId = sessionId,
            Role = VKChatRole.User,
            Content = "Test History",
            TokenCount = 10,
            CreatedAt = now
        };

        _dbContext.Echoes.Add(echo);
        await _dbContext.SaveChangesAsync();

        // Act
        var result = await store.GetHistoryAsync(sessionId);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().ContainSingle();
        result.Value.First().Content.Should().Be("Test History");
    }

    [Fact]
    public async Task SaveHistoryAsync_WhenTraceNull_ThrowsArgumentNullException()
    {
        // Arrange
        var store = CreateStore();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => store.SaveHistoryAsync(null!));
    }

    [Fact]
    public async Task SaveHistoryAsync_WhenValidTrace_DelegatesToBatchAndCommitsUnitOfWork()
    {
        // Arrange
        var store = CreateStore();
        var trace = new VKEchoTrace
        {
            Id = new VKEchoId(Guid.NewGuid()),
            SessionId = new VKSessionId(Guid.NewGuid()),
            Role = VKChatRole.User,
            Content = "Saved message",
            TokenCount = 10,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // Act
        var result = await store.SaveHistoryAsync(trace);

        // Assert
        result.Should().BeSuccess();
        _repositoryMock.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<VKPsycheEchoEntity>>(col => col.Count == 1 && col[0].Content == "Saved message"),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveHistoryBatchAsync_WhenTracesEmpty_ReturnsSuccessImmediately()
    {
        // Arrange
        var store = CreateStore();

        // Act
        var result = await store.SaveHistoryBatchAsync([]);

        // Assert
        result.Should().BeSuccess();
        _repositoryMock.Verify(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<VKPsycheEchoEntity>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveHistoryBatchAsync_WhenRepositoryThrows_ReturnsExecutionFailedFailure()
    {
        // Arrange
        var store = CreateStore();
        var trace = new VKEchoTrace
        {
            Id = new VKEchoId(Guid.NewGuid()),
            SessionId = new VKSessionId(Guid.NewGuid()),
            Role = VKChatRole.User,
            Content = "Failed message",
            TokenCount = 5,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _repositoryMock
            .Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<VKPsycheEchoEntity>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Insert error"));

        // Act
        var result = await store.SaveHistoryBatchAsync([trace]);

        // Assert
        result.Should().BeFailure(VKPersistenceErrors.Database.ExecutionFailed);
    }
}
