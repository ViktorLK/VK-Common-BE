using VK.Blocks.Core;
using FluentAssertions;
using VK.Blocks.Persistence.EFCore.Tests;
using Xunit;

namespace VK.Blocks.Persistence.EFCore.IntegrationTests.Caches;

/// <summary>
/// Unit tests for the EF Core caching mechanisms.
/// </summary>
public class EfCoreCacheTests
{
    /// <summary>
    /// Verifies that <see cref="VKTypeMetadataCache"/> correctly detects interface implementation on types.
    /// </summary>
    [Fact]
    public void VKTypeMetadataCache_DetectsInterfacesCorrectly()
    {
        // Rationale: TestProduct implements IVKFullAuditable (IVKAuditable, IVKSoftDeletable, IVKDeletionAudited).
        VKTypeMetadataCache.IsAuditable<TestProduct>().Should().BeTrue();
        VKTypeMetadataCache.IsSoftDelete<TestProduct>().Should().BeTrue();
        VKTypeMetadataCache.IsDeletionAudited<TestProduct>().Should().BeTrue();

        // Rationale: Object implements neither of the target interfaces.
        VKTypeMetadataCache.IsAuditable<object>().Should().BeFalse();
        VKTypeMetadataCache.IsSoftDelete<object>().Should().BeFalse();
        VKTypeMetadataCache.IsDeletionAudited<object>().Should().BeFalse();

        // Rationale: Custom class implementing only one of the interfaces.
        VKTypeMetadataCache.IsAuditable<OnlyAuditable>().Should().BeTrue();
        VKTypeMetadataCache.IsSoftDelete<OnlyAuditable>().Should().BeFalse();
        VKTypeMetadataCache.IsDeletionAudited<OnlyAuditable>().Should().BeFalse();
    }
#if NET8_0
    /// <summary>
    /// Verifies that <see cref="EfCoreMethodInfoCache{T}"/> correctly resolves method information.
    /// </summary>
    [Fact]
    public void EfCoreMethodInfoCache_ResolvesMethods()
    {
        // Act
        var setValMethod = EfCoreMethodInfoCache<TestProduct>.SetPropertyValueMethod;
        var setExprMethod = EfCoreMethodInfoCache<TestProduct>.SetPropertyExpressionMethod;

        // Assert
        setValMethod.Should().NotBeNull();
        setValMethod.Name.Should().Be("SetProperty");

        setExprMethod.Should().NotBeNull();
        setExprMethod.Name.Should().Be("SetProperty");
    }
#endif
    /// <summary>
    /// Verifies that <see cref="VKExpressionCache"/> correctly caches compiled delegates.
    /// </summary>
    [Fact]
    public void VKExpressionCache_GetOrCompile_CachesDelegate()
    {
        // Arrange
        VKExpressionCache.Clear<TestProduct, Guid>();
        System.Linq.Expressions.Expression<Func<TestProduct, Guid>> expr = x => x.Id;

        // Act
        var compiled1 = VKExpressionCache.GetOrCompile(expr);
        var compiled2 = VKExpressionCache.GetOrCompile(expr);

        // Assert
        compiled1.Should().NotBeNull();
        compiled2.Should().NotBeNull();
        compiled1.Should().BeSameAs(compiled2);
        VKExpressionCache.GetCount<TestProduct, Guid>().Should().Be(1);
    }

    /// <summary>
    /// Verifies that <see cref="VKExpressionCache.Clear{TInput, TResult}"/> correctly resets the cache.
    /// </summary>
    [Fact]
    public void VKExpressionCache_Clear_ResetsCache()
    {
        // Arrange
        VKExpressionCache.Clear<TestProduct, Guid>();
        System.Linq.Expressions.Expression<Func<TestProduct, Guid>> expr = x => x.Id;
        VKExpressionCache.GetOrCompile(expr);

        // Act
        VKExpressionCache.Clear<TestProduct, Guid>();

        // Assert
        VKExpressionCache.GetCount<TestProduct, Guid>().Should().Be(0);
    }

    /// <summary>
    /// A test class that only implements <see cref="IVKAuditable"/>.
    /// </summary>
    public class OnlyAuditable : IVKAuditable
    {
        public DateTimeOffset CreatedAt { get; set; }
        public VKUserId? CreatedBy { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public VKUserId? UpdatedBy { get; set; }
    }
}





