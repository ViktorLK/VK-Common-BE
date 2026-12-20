using AutoFixture;
using AutoFixture.AutoMoq;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.Persistence.EFCore.Interceptors.Internal;
using Xunit;

namespace VK.Blocks.Persistence.EFCore.IntegrationTests.Interceptors;

/// <summary>
/// Unit tests for <see cref="VKSoftDeleteInterceptor"/>.
/// </summary>
public class VKSoftDeleteInterceptorTests
{
    private readonly IFixture _fixture;

    private readonly Mock<IVKEntityLifecycleProcessor> _processorMock;

    private readonly Mock<ILogger<VKSoftDeleteInterceptor>> _loggerMock;

    private readonly VKSoftDeleteInterceptor _sut;

    /// <summary>
    /// Initializes a new instance of the <see cref="VKSoftDeleteInterceptorTests"/> class.
    /// </summary>
    public VKSoftDeleteInterceptorTests()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _processorMock = _fixture.Freeze<Mock<IVKEntityLifecycleProcessor>>();
        _loggerMock = _fixture.Freeze<Mock<ILogger<VKSoftDeleteInterceptor>>>();
        _sut = new VKSoftDeleteInterceptor(_processorMock.Object, _loggerMock.Object);
    }

    /// <summary>
    /// Verifies that <see cref="VKSoftDeleteInterceptor.SavingChanges"/> calls <see cref="IVKEntityLifecycleProcessor.ProcessSoftDelete"/>.
    /// </summary>
    [Fact]
    public void SavingChanges_ValidContext_CallsProcessSoftDelete()
    {
        // Arrange
        var contextMock = new Mock<DbContext>();
        var eventData = new DbContextEventData(
            null!,
            null!,
            contextMock.Object);

        // Act
        _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        _processorMock.Verify(x => x.ProcessSoftDelete(contextMock.Object), Times.Once);
    }

    /// <summary>
    /// Verifies that <see cref="VKSoftDeleteInterceptor.SavingChanges"/> throws <see cref="InvalidOperationException"/> when the context is null.
    /// </summary>
    [Fact]
    public void SavingChanges_NullContext_ThrowsInvalidOperationException()
    {
        // Arrange
        var eventData = new DbContextEventData(
            null!,
            null!,
            null);

        // Act
        Action act = () => _sut.SavingChanges(eventData, new InterceptionResult<int>());

        // Assert
        act.Should().Throw<InvalidOperationException>()
           .WithMessage("*Context is null*");
    }

    /// <summary>
    /// Verifies that <see cref="VKSoftDeleteInterceptor.SavingChangesAsync"/> calls <see cref="IVKEntityLifecycleProcessor.ProcessSoftDelete"/>.
    /// </summary>
    [Fact]
    public async Task SavingChangesAsync_ValidContext_CallsProcessSoftDelete()
    {
        // Arrange
        var contextMock = new Mock<DbContext>();
        var eventData = new DbContextEventData(
            null!,
            null!,
            contextMock.Object);

        // Act
        await _sut.SavingChangesAsync(eventData, new InterceptionResult<int>());

        // Assert
        _processorMock.Verify(x => x.ProcessSoftDelete(contextMock.Object), Times.Once);
    }

    /// <summary>
    /// Verifies that <see cref="VKSoftDeleteInterceptor.SavingChangesAsync"/> throws <see cref="InvalidOperationException"/> when the context is null.
    /// </summary>
    [Fact]
    public async Task SavingChangesAsync_NullContext_ThrowsInvalidOperationException()
    {
        // Arrange
        var eventData = new DbContextEventData(
            null!,
            null!,
            null);

        // Act
        Func<Task> act = async () => await _sut.SavingChangesAsync(eventData, new InterceptionResult<int>());

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
           .WithMessage("*Context is null*");
    }
}






