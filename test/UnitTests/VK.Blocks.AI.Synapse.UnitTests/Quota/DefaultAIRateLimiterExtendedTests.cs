using System;
using System.Threading.Tasks;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Quota.Internal;
using VK.Blocks.AI.Synapse.UnitTests.Builders;

namespace VK.Blocks.AI.Synapse.UnitTests.Quota;

public sealed class DefaultAIRateLimiterExtendedTests
{
    [Fact]
    public async Task TpmLimit_EnforcesTokenBucketAndReportsRetryAfter()
    {
        using var limiter = new DefaultAIRateLimiter(new VKQuotaOptions { DefaultMaxConcurrency = 5, DefaultRequestsPerMinute = 60 });
        var conn = new VKAIConnectionBuilder().WithId("c-tpm").WithMaxConcurrency(5).Build() with { TpmLimit = 1000 };

        limiter.HasAvailableCapacity(conn, 1500).Should().BeFalse();
        limiter.HasAvailableCapacity(conn, 600).Should().BeTrue();

        // Exceeding total TPM limit fails immediately without retryAfter
        using (var tooBig = await limiter.AcquireLeaseAsync(conn, "r-big", 1500))
        {
            tooBig.IsAcquired.Should().BeFalse();
            tooBig.RetryAfter.Should().BeNull();
        }

        // Consume 800 tokens
        using (var first = await limiter.AcquireLeaseAsync(conn, "r-1", 800))
        {
            first.IsAcquired.Should().BeTrue();
        }

        limiter.HasAvailableCapacity(conn, 500).Should().BeFalse();

        // Remaining 200 tokens < 500 -> rejected with positive RetryAfter
        using (var second = await limiter.AcquireLeaseAsync(conn, "r-2", 500))
        {
            second.IsAcquired.Should().BeFalse();
            second.RetryAfter.Should().NotBeNull();
            second.RetryAfter!.Value.Should().BeGreaterThan(TimeSpan.Zero);
        }
    }

    [Fact]
    public async Task DynamicLimitChange_RetiresBusyEntryAndReplacesIdleEntry()
    {
        using var limiter = new DefaultAIRateLimiter(new VKQuotaOptions { DefaultMaxConcurrency = 2, DefaultRequestsPerMinute = 100 });
        var connV1 = new VKAIConnectionBuilder().WithId("c-dyn").WithMaxConcurrency(2).Build() with { RpmLimit = 100, TpmLimit = 5000 };
        var connV2 = connV1 with { MaxConcurrency = 4, RpmLimit = 200, TpmLimit = 10000 };
        var connV3 = connV2 with { MaxConcurrency = 1, RpmLimit = 50, TpmLimit = 2000 };

        // Acquire while V1 is active (busy), then upgrade to V2 -> V1 is retired
        using (var busyLease = await limiter.AcquireLeaseAsync(connV1, "r-1", 100))
        {
            busyLease.IsAcquired.Should().BeTrue();
            limiter.HasAvailableCapacity(connV2, 100).Should().BeTrue();

            using var v2Lease = await limiter.AcquireLeaseAsync(connV2, "r-2", 100);
            v2Lease.IsAcquired.Should().BeTrue();
        }

        // Now idle -> check HasAvailableCapacity with V3 and acquire V3 to drain retired entries
        limiter.HasAvailableCapacity(connV3, 100).Should().BeTrue();
        using var v3Lease = await limiter.AcquireLeaseAsync(connV3, "r-3", 100);
        v3Lease.IsAcquired.Should().BeTrue();
    }

    [Fact]
    public async Task Dispose_RejectsSubsequentOperationsAndIsIdempotent()
    {
        var limiter = new DefaultAIRateLimiter(new VKQuotaOptions());
        var conn = new VKAIConnectionBuilder().WithId("c-disp").Build();

        using (var lease = await limiter.AcquireLeaseAsync(conn, "r-1"))
        {
            lease.IsAcquired.Should().BeTrue();
        }

        limiter.Dispose();
        limiter.Dispose();

        limiter.HasAvailableCapacity(conn).Should().BeFalse();
        await FluentActions.Invoking(() => limiter.AcquireLeaseAsync(conn, "r-2").AsTask())
            .Should().ThrowAsync<ObjectDisposedException>();
    }
}
