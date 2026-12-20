using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;
using VK.Blocks.Authorization.Permissions.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.Permissions.Internal;

public sealed class PermissionStoreExtensionsTests
{
    private const string SyncKey = "VK_Authorization_Permissions";
    private readonly IVKPermissionStore _store = Substitute.For<IVKPermissionStore>();
    private readonly IVKSyncStateStore _stateStore = Substitute.For<IVKSyncStateStore>();
    private readonly List<VKPermission> _permissions = new()
    {
        new VKPermission { Name = "User.Read", Description = "Read User", Module = "Identity" }
    };
    private readonly string _currentHash = "abc";

    [Fact]
    public async Task SyncIfChangedAsync_WhenHashesMatch_ShouldNotSync()
    {
        // Arrange
        _stateStore.GetLastHashAsync(SyncKey, Arg.Any<CancellationToken>()).Returns(_currentHash);

        // Act
        var result = await _store.SyncIfChangedAsync(_stateStore, _permissions, _currentHash);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.DidNotReceive().SyncPermissionsAsync(Arg.Any<IEnumerable<VKPermission>>(), Arg.Any<CancellationToken>());
        await _stateStore.DidNotReceive().UpdateHashAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncIfChangedAsync_WhenHashesDiffer_ShouldSyncAndUpdateHash()
    {
        // Arrange
        _stateStore.GetLastHashAsync(SyncKey, Arg.Any<CancellationToken>()).Returns("old");
        _store.SyncPermissionsAsync(_permissions, Arg.Any<CancellationToken>()).Returns(VKResult.Success());
        _stateStore.UpdateHashAsync(SyncKey, _currentHash, Arg.Any<CancellationToken>()).Returns(VKResult.Success());

        // Act
        var result = await _store.SyncIfChangedAsync(_stateStore, _permissions, _currentHash);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SyncPermissionsAsync(_permissions, Arg.Any<CancellationToken>());
        await _stateStore.Received(1).UpdateHashAsync(SyncKey, _currentHash, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncIfChangedAsync_WhenSyncFails_ShouldReturnFailureAndNotUpdateHash()
    {
        // Arrange
        _stateStore.GetLastHashAsync(SyncKey, Arg.Any<CancellationToken>()).Returns("old");
        var error = new VKError("Sync.Failed", "Sync failed");
        _store.SyncPermissionsAsync(_permissions, Arg.Any<CancellationToken>()).Returns(VKResult.Failure(error));

        // Act
        var result = await _store.SyncIfChangedAsync(_stateStore, _permissions, _currentHash);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(error);
        await _stateStore.DidNotReceive().UpdateHashAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncIfChangedAsync_WhenUpdateHashFails_ShouldReturnFailure()
    {
        // Arrange
        _stateStore.GetLastHashAsync(SyncKey, Arg.Any<CancellationToken>()).Returns("old");
        _store.SyncPermissionsAsync(_permissions, Arg.Any<CancellationToken>()).Returns(VKResult.Success());
        var error = new VKError("Update.Failed", "Update failed");
        _stateStore.UpdateHashAsync(SyncKey, _currentHash, Arg.Any<CancellationToken>()).Returns(VKResult.Failure(error));

        // Act
        var result = await _store.SyncIfChangedAsync(_stateStore, _permissions, _currentHash);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.FirstError.Should().Be(error);
    }
}
