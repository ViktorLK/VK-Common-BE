using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Caching;
using VK.Blocks.Caching.ObjectCache.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Caching.UnitTests;

public sealed class CachingTests
{
    private sealed class ThrowingHybridCache : HybridCache
    {
        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default)
            => ValueTask.FromException<T>(new InvalidOperationException("cache down"));

        public override ValueTask SetAsync<T>(
            string key,
            T value,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default)
            => ValueTask.FromException(new InvalidOperationException("cache down"));

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
            => ValueTask.FromException(new InvalidOperationException("cache down"));

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
            => ValueTask.FromException(new InvalidOperationException("cache down"));
    }

    private static HybridCache CreateInMemoryHybridCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    [Fact]
    public void VKCacheValue_ShouldDistinguishMissHitAndCachedNull()
    {
        var miss = VKCacheValue<string>.NoValue;
        miss.HasValue.Should().BeFalse();
        miss.Value.Should().BeNull();

        var hit = VKCacheValue<string>.ValueOf("hello");
        hit.HasValue.Should().BeTrue();
        hit.Value.Should().Be("hello");

        var cachedNull = VKCacheValue<string>.ValueOf(null);
        cachedNull.HasValue.Should().BeTrue();
        cachedNull.Value.Should().BeNull();
    }

    [Fact]
    public void DefaultCacheKeyBuilder_ShouldApplyGlobalPrefixAndTenantIsolation()
    {
        var defaultTenant = new Mock<IVKTenantCoordinate>();
        defaultTenant.Setup(t => t.TenantId).Returns(VKTenantId.Default);

        var builderNoPrefix = new DefaultCacheKeyBuilder(new VKCachingOptions { KeyPrefix = "" }, defaultTenant.Object);
        builderNoPrefix.BuildKey("user:1").Should().Be("global:user:1");

        var builderWithPrefix = new DefaultCacheKeyBuilder(new VKCachingOptions { KeyPrefix = "app" }, defaultTenant.Object);
        builderWithPrefix.BuildKey("user:1").Should().Be("app:global:user:1");

        var tenantId = new VKTenantId(Guid.NewGuid());
        var specificTenant = new Mock<IVKTenantCoordinate>();
        specificTenant.Setup(t => t.TenantId).Returns(tenantId);

        var tenantBuilder = new DefaultCacheKeyBuilder(new VKCachingOptions { KeyPrefix = "app" }, specificTenant.Object);
        tenantBuilder.BuildKey("user:1").Should().Be($"app:{tenantId}:user:1");
    }

    [Fact]
    public async Task DefaultCacheBlock_WithHybridCache_ShouldSetGetGetOrSetRemoveAndInvalidateByTag()
    {
        var hybridCache = CreateInMemoryHybridCache();
        var tenantCoord = new Mock<IVKTenantCoordinate>();
        tenantCoord.Setup(t => t.TenantId).Returns(VKTenantId.Default);

        var keyBuilder = new DefaultCacheKeyBuilder(new VKCachingOptions { KeyPrefix = "test" }, tenantCoord.Object);
        var lockProvider = new Mock<IVKDistributedLockProvider>();

        var cacheBlock = new DefaultCacheBlock(
            hybridCache,
            keyBuilder,
            lockProvider.Object,
            new VKCachingOptions(),
            NullLogger<DefaultCacheBlock>.Instance);

        var miss = await cacheBlock.GetAsync<string>("missing-key");
        miss.IsSuccess.Should().BeTrue();
        miss.Value!.HasValue.Should().BeFalse();

        var setRes = await cacheBlock.SetAsync("greeting", "hello", new VKCacheOptions
        {
            Expiration = TimeSpan.FromMinutes(5),
            Tags = ["tag-a"]
        });
        setRes.IsSuccess.Should().BeTrue();

        var hit = await cacheBlock.GetAsync<string>("greeting");
        hit.IsSuccess.Should().BeTrue();
        hit.Value!.HasValue.Should().BeTrue();
        hit.Value.Value.Should().Be("hello");

        var factoryCalls = 0;
        var first = await cacheBlock.GetOrSetAsync("computed", _ =>
        {
            factoryCalls++;
            return Task.FromResult("val-1");
        }, new VKCacheOptions { Tags = ["tag-a"] });

        var second = await cacheBlock.GetOrSetAsync("computed", _ =>
        {
            factoryCalls++;
            return Task.FromResult("val-2");
        });

        first.Value.Should().Be("val-1");
        second.Value.Should().Be("val-1");
        factoryCalls.Should().Be(1);

        (await cacheBlock.RemoveAsync("greeting")).IsSuccess.Should().BeTrue();
        (await cacheBlock.GetAsync<string>("greeting")).Value!.HasValue.Should().BeFalse();

        (await cacheBlock.RemoveByTagAsync("tag-a")).IsSuccess.Should().BeTrue();
        (await cacheBlock.GetAsync<string>("computed")).Value!.HasValue.Should().BeFalse();
    }

    [Fact]
    public async Task DefaultCacheBlock_WhenCacheThrows_ShouldRespectSuppressErrorsAndFallbackFactory()
    {
        var tenantCoord = new Mock<IVKTenantCoordinate>();
        tenantCoord.Setup(t => t.TenantId).Returns(VKTenantId.Default);
        var keyBuilder = new DefaultCacheKeyBuilder(new VKCachingOptions(), tenantCoord.Object);

        var cacheBlock = new DefaultCacheBlock(
            new ThrowingHybridCache(),
            keyBuilder,
            new Mock<IVKDistributedLockProvider>().Object,
            new VKCachingOptions(),
            NullLogger<DefaultCacheBlock>.Instance);

        // GetAsync treats exceptions as cache miss
        var getRes = await cacheBlock.GetAsync<string>("k");
        getRes.IsSuccess.Should().BeTrue();
        getRes.Value!.HasValue.Should().BeFalse();

        // SetAsync suppresses errors by default, returns failure when SuppressErrors = false
        (await cacheBlock.SetAsync("k", "v")).IsSuccess.Should().BeTrue();
        var strictSet = await cacheBlock.SetAsync("k", "v", new VKCacheOptions { SuppressErrors = false });
        strictSet.IsFailure.Should().BeTrue();
        strictSet.FirstError.Code.Should().Be(VKCachingErrors.ProviderError.Code);

        // GetOrSetAsync falls back to factory on cache failure
        var fallbackOk = await cacheBlock.GetOrSetAsync("k", _ => Task.FromResult("direct-value"));
        fallbackOk.IsSuccess.Should().BeTrue();
        fallbackOk.Value.Should().Be("direct-value");

        // When fallback factory also throws, returns ProviderError
        var fallbackFail = await cacheBlock.GetOrSetAsync<string>("k", _ => throw new InvalidOperationException("db down"));
        fallbackFail.IsFailure.Should().BeTrue();
        fallbackFail.FirstError.Code.Should().Be(VKCachingErrors.ProviderError.Code);

        // Remove and RemoveByTag return ProviderError
        (await cacheBlock.RemoveAsync("k")).FirstError.Code.Should().Be(VKCachingErrors.ProviderError.Code);
        (await cacheBlock.RemoveByTagAsync("t")).FirstError.Code.Should().Be(VKCachingErrors.ProviderError.Code);
    }

    [Fact]
    public async Task DefaultCacheBlock_AcquireLockAsync_ShouldBuildLockKeyAndHandleNullOrException()
    {
        var tenantCoord = new Mock<IVKTenantCoordinate>();
        tenantCoord.Setup(t => t.TenantId).Returns(VKTenantId.Default);
        var keyBuilder = new DefaultCacheKeyBuilder(new VKCachingOptions { KeyPrefix = "svc" }, tenantCoord.Object);

        var handleMock = new Mock<IVKDistributedLockHandle>();
        var lockProviderMock = new Mock<IVKDistributedLockProvider>();
        lockProviderMock
            .Setup(p => p.TryAcquireLockAsync("svc:global:lock:order-1", TimeSpan.FromSeconds(15), It.IsAny<CancellationToken>()))
            .ReturnsAsync(handleMock.Object);
        lockProviderMock
            .Setup(p => p.TryAcquireLockAsync("svc:global:lock:busy", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IVKDistributedLockHandle?)null);
        lockProviderMock
            .Setup(p => p.TryAcquireLockAsync("svc:global:lock:err", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("redis down"));

        var cacheBlock = new DefaultCacheBlock(
            CreateInMemoryHybridCache(),
            keyBuilder,
            lockProviderMock.Object,
            new VKCachingOptions(),
            NullLogger<DefaultCacheBlock>.Instance);

        var okLock = await cacheBlock.AcquireLockAsync("order-1", new VKLockOptions { LockTimeout = TimeSpan.FromSeconds(15) });
        okLock.IsSuccess.Should().BeTrue();
        okLock.Value.Should().BeSameAs(handleMock.Object);

        var busyLock = await cacheBlock.AcquireLockAsync("busy");
        busyLock.IsFailure.Should().BeTrue();
        busyLock.FirstError.Code.Should().Be(VKCachingErrors.LockAcquisitionFailed.Code);

        var errLock = await cacheBlock.AcquireLockAsync("err");
        errLock.IsFailure.Should().BeTrue();
        errLock.FirstError.Code.Should().Be(VKCachingErrors.LockAcquisitionFailed.Code);
    }
}
