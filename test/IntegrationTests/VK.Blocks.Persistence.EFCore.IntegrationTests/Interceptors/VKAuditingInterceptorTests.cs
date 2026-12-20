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
/// Unit tests for <see cref="VKAuditingInterceptor"/>.
/// </summary>
public class VKAuditingInterceptorTests
{
    private readonly IFixture _fixture;

    private readonly Mock<IVKEntityLifecycleProcessor> _processorMock;

    private readonly Mock<ILogger<VKAuditingInterceptor>> _loggerMock;

    private readonly VKAuditingInterceptor _sut;

    /// <summary>
    /// Initializes a new instance of the <see cref="VKAuditingInterceptorTests"/> class.
    /// </summary>
    public VKAuditingInterceptorTests()
    {
        _fixture = new Fixture().Customize(new AutoMoqCustomization());
        _processorMock = _fixture.Freeze<Mock<IVKEntityLifecycleProcessor>>();
        _loggerMock = _fixture.Freeze<Mock<ILogger<VKAuditingInterceptor>>>();
        _sut = new VKAuditingInterceptor(_processorMock.Object, _loggerMock.Object);
    }

    /// <summary>
    /// Verifies that <see cref="VKAuditingInterceptor.SavingChanges"/> calls <see cref="IVKEntityLifecycleProcessor.ProcessAuditing"/>.
    /// </summary>
    [Fact]
    public void SavingChanges_ValidContext_CallsProcessAuditing()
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
        _processorMock.Verify(x => x.ProcessAuditing(contextMock.Object), Times.Once);
    }

    /// <summary>
    /// Verifies that <see cref="VKAuditingInterceptor.SavingChanges"/> throws <see cref="InvalidOperationException"/> when the context is null.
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
    /// Verifies that <see cref="VKAuditingInterceptor.SavingChangesAsync"/> calls <see cref="IVKEntityLifecycleProcessor.ProcessAuditing"/>.
    /// </summary>
    [Fact]
    public async Task SavingChangesAsync_ValidContext_CallsProcessAuditing()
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
        _processorMock.Verify(x => x.ProcessAuditing(contextMock.Object), Times.Once);
    }

    /// <summary>
    /// Verifies that <see cref="VKAuditingInterceptor.SavingChangesAsync"/> throws <see cref="InvalidOperationException"/> when the context is null.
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




