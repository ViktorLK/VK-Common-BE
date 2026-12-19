using VK.Blocks.AI.Psyche.UnitTests.Builders;

namespace VK.Blocks.AI.Psyche.UnitTests.Session;

/// <summary>
/// Unit tests for <see cref="VKSessionThread"/> aggregate root.
/// Follows AP.01, CS.01, and DL.01 rules.
/// </summary>
public sealed class VKSessionThreadTests : VKUnitTestBase
{
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Create_WithValidParameters_ReturnsSuccess()
    {
        // Arrange
        var id = new VKSessionId(Guid.NewGuid());

        // Act
        var result = VKSessionThread.Create(id, _now, VKSessionMode.Continuous);

        // Assert
        result.Should().BeSuccess();
        var thread = result.Value!;
        thread.Id.Should().Be(id);
        thread.Mode.Should().Be(VKSessionMode.Continuous);
        thread.Status.Should().Be(VKSessionStatus.Active);
        thread.TurnCount.Should().Be(0);
        thread.CreatedAt.Should().Be(_now);
        thread.UpdatedAt.Should().BeNull();
    }

    [Fact]
    public void Create_WithEmptyId_ThrowsException()
    {
        // Act
        Action act = () => VKSessionThread.Create(VKSessionId.Empty, _now);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Rehydrate_WithValidParameters_RestoresAggregate()
    {
        // Arrange
        var id = new VKSessionId(Guid.NewGuid());

        // Act
        var thread = VKSessionThread.Rehydrate(
            id,
            VKSessionMode.Isolated,
            parentSessionId: null,
            forkSourceSessionId: null,
            forkPointEchoId: null,
            status: VKSessionStatus.Active,
            turnCount: 5,
            createdAt: _now.AddDays(-1),
            updatedAt: _now,
            lastActivityAt: _now,
            rowVersion: null,
            baseTurnOffset: 3,
            isSandbox: true);

        // Assert
        thread.Id.Should().Be(id);
        thread.TurnCount.Should().Be(5);
        thread.BaseTurnOffset.Should().Be(3);
        thread.AbsoluteTurnCount.Should().Be(8);
        thread.IsSandbox.Should().BeTrue();
    }

    [Fact]
    public void IncrementTurn_WhenActive_IncrementsTurnCount()
    {
        // Arrange
        var thread = new VKSessionThreadBuilder().WithCreatedAt(_now).Build();

        // Act
        var result = thread.IncrementTurn(_now.AddMinutes(1));

        // Assert
        result.Should().BeSuccess();
        thread.TurnCount.Should().Be(1);
        thread.LastActivityAt.Should().Be(_now.AddMinutes(1));
        thread.UpdatedAt.Should().Be(_now.AddMinutes(1));
    }

    [Fact]
    public void IncrementTurn_WhenNotActive_ReturnsFailure()
    {
        // Arrange
        var thread = new VKSessionThreadBuilder().WithCreatedAt(_now).Build();
        thread.Close(_now);

        // Act
        var result = thread.IncrementTurn(_now.AddMinutes(1));

        // Assert
        result.Should().BeFailure(VKSessionErrors.SessionNotActive);
    }

    [Fact]
    public void ChangeStatus_WhenClosedToActive_ReturnsFailure()
    {
        // Arrange
        var thread = new VKSessionThreadBuilder().WithCreatedAt(_now).Build();
        thread.Close(_now);

        // Act
        var result = thread.ChangeStatus(VKSessionStatus.Active, _now);

        // Assert
        result.Should().BeFailure(VKSessionErrors.SessionNotActive);
    }

    [Fact]
    public void Create_WithParentAndForkSource_SetsBothLineageProperties()
    {
        // Arrange
        var id = new VKSessionId(Guid.NewGuid());
        var parentId = new VKSessionId(Guid.NewGuid());
        var forkSourceId = new VKSessionId(Guid.NewGuid());
        var echoId = new VKEchoId(Guid.NewGuid());

        // Act
        var result = VKSessionThread.Create(
            id,
            _now,
            mode: VKSessionMode.Continuous,
            parentSessionId: parentId,
            forkSourceSessionId: forkSourceId,
            forkPointEchoId: echoId);

        // Assert
        result.Should().BeSuccess();
        var thread = result.Value!;
        thread.ParentSessionId.Should().Be(parentId);
        thread.ForkSourceSessionId.Should().Be(forkSourceId);
        thread.ForkPointEchoId.Should().Be(echoId);
    }

    [Fact]
    public void Create_WithForkSourceWithoutForkPoint_ReturnsMissingForkPointFailure()
    {
        // Arrange
        var id = new VKSessionId(Guid.NewGuid());
        var forkSourceId = new VKSessionId(Guid.NewGuid());

        // Act
        var result = VKSessionThread.Create(
            id,
            _now,
            mode: VKSessionMode.Isolated,
            parentSessionId: null,
            forkSourceSessionId: forkSourceId,
            forkPointEchoId: null);

        // Assert
        result.Should().BeFailure(VKSessionErrors.MissingForkPoint);
    }

    [Fact]
    public void Create_WithNegativeBaseTurnOffset_ReturnsInvalidTurnCountFailure()
    {
        // Arrange
        var id = new VKSessionId(Guid.NewGuid());

        // Act
        var result = VKSessionThread.Create(id, _now, baseTurnOffset: -1);

        // Assert
        result.Should().BeFailure(VKSessionErrors.InvalidTurnCount);
    }

    [Fact]
    public void SetBaseTurnOffset_WithNegativeOffset_ReturnsInvalidTurnCountFailure()
    {
        // Arrange
        var thread = new VKSessionThreadBuilder().WithCreatedAt(_now).Build();

        // Act
        var result = thread.SetBaseTurnOffset(-5);

        // Assert
        result.Should().BeFailure(VKSessionErrors.InvalidTurnCount);
    }

    [Fact]
    public void CreateContinuousChild_WithValidChild_InheritsLineageAndOffset()
    {
        // Arrange
        var thread = new VKSessionThreadBuilder().WithCreatedAt(_now).WithMode(VKSessionMode.Continuous).Build();
        thread.IncrementTurn(_now.AddMinutes(1));
        thread.IncrementTurn(_now.AddMinutes(2));
        var childId = new VKSessionId(Guid.NewGuid());

        // Act
        var result = thread.CreateContinuousChild(childId, _now.AddMinutes(3));

        // Assert
        result.Should().BeSuccess();
        var child = result.Value!;
        child.Id.Should().Be(childId);
        child.Mode.Should().Be(VKSessionMode.Continuous);
        child.ParentSessionId.Should().Be(thread.Id);
        child.ForkSourceSessionId.Should().BeNull();
        child.ForkPointEchoId.Should().BeNull();
        child.BaseTurnOffset.Should().Be(2);
        child.TurnCount.Should().Be(0);
        child.AbsoluteTurnCount.Should().Be(2);
    }

    [Fact]
    public void Fork_WithValidParameters_CreatesContinuousBranchWithForkSourceAndParent()
    {
        // Arrange
        var thread = new VKSessionThreadBuilder().WithCreatedAt(_now).WithMode(VKSessionMode.Continuous).Build();
        thread.IncrementTurn(_now.AddMinutes(1));
        var childId = new VKSessionId(Guid.NewGuid());
        var echoId = new VKEchoId(Guid.NewGuid());

        // Act
        var result = thread.Fork(childId, echoId, _now.AddMinutes(5));

        // Assert
        result.Should().BeSuccess();
        var child = result.Value!;
        child.Id.Should().Be(childId);
        child.Mode.Should().Be(VKSessionMode.Continuous);
        child.ParentSessionId.Should().Be(thread.Id);
        child.ForkSourceSessionId.Should().Be(thread.Id);
        child.ForkPointEchoId.Should().Be(echoId);
        child.BaseTurnOffset.Should().Be(0);
        child.TurnCount.Should().Be(0);
    }
}
