using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.Core;
using VK.Blocks.Infrastructure.Caching.Internal;
using VK.Blocks.Infrastructure.Concurrency;
using VK.Blocks.Infrastructure.Configuration;
using VK.Blocks.Infrastructure.Configuration.Internal;
using VK.Blocks.Infrastructure.Diagnostics;
using VK.Blocks.Infrastructure.Expressions;
using VK.Blocks.Infrastructure.Memory;
using VK.Blocks.Infrastructure.Observability;

namespace VK.Blocks.Infrastructure.UnitTests;

public sealed class InfrastructureTests
{
    private sealed class SampleModel
    {
        public string? Name { get; set; }
        public int Count { get; set; }
    }

    private sealed class MergeableOptions : IVKBlockOptions
    {
        public static string SectionName => "SampleOptions";
        public string? Endpoint { get; set; }
        public int TimeoutSeconds { get; set; }
        public bool Enabled { get; set; }
    }

    [Fact]
    public void ExpressionCompilerAndReflectionCache_ShouldCacheCompiledDelegatesAndProperties()
    {
        var compileCount = 0;
        var d1 = ExpressionCompiler.GetOrCompile<Func<SampleModel, string?>>(
            typeof(SampleModel),
            nameof(SampleModel.Name),
            "test-op",
            () =>
            {
                compileCount++;
                return m => m.Name;
            });

        var d2 = ExpressionCompiler.GetOrCompile<Func<SampleModel, string?>>(
            typeof(SampleModel),
            nameof(SampleModel.Name),
            "test-op",
            () =>
            {
                compileCount++;
                return m => m.Name;
            });

        compileCount.Should().Be(1);
        d1.Should().BeSameAs(d2);

        var props1 = ReflectionCache.GetProperties(typeof(SampleModel));
        var props2 = ReflectionCache.GetProperties(typeof(SampleModel));
        props1.Should().BeSameAs(props2);
        props1.Should().HaveCount(2);

        ReflectionCache.GetProperty(typeof(SampleModel), "name")!.Name.Should().Be(nameof(SampleModel.Name));
        ReflectionCache.GetProperty(typeof(SampleModel), "DoesNotExist").Should().BeNull();
    }

    [Fact]
    public void VKCompiledAccessor_ShouldReadReferenceAndValuePropertiesAndThrowWhenMissing()
    {
        var model = new SampleModel { Name = "vk", Count = 42 };

        var nameGetter = VKCompiledAccessor.GetGetter<SampleModel>("Name");
        var countGetter = VKCompiledAccessor.GetGetter<SampleModel>("count");

        nameGetter(model).Should().Be("vk");
        countGetter(model).Should().Be(42);

        var actMissing = () => VKCompiledAccessor.GetGetter<SampleModel>("MissingProp");
        actMissing.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task VKValueTaskLock_ShouldSerializeAccessAndHandleDoubleDispose()
    {
        var asyncLock = new VKValueTaskLock();
        var counter = 0;
        var maxConcurrent = 0;
        var currentConcurrent = 0;

        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var handle = await asyncLock.LockAsync();
            var active = Interlocked.Increment(ref currentConcurrent);
            maxConcurrent = Math.Max(maxConcurrent, active);
            await Task.Delay(5);
            counter++;
            Interlocked.Decrement(ref currentConcurrent);
        });

        await Task.WhenAll(tasks);

        counter.Should().Be(10);
        maxConcurrent.Should().Be(1);

        var releaser = await asyncLock.LockAsync();
        releaser.Dispose();
        releaser.Dispose();

        // Lock should still only permit a single holder after double dispose
        using var held = await asyncLock.LockAsync();
        using var cts = new CancellationTokenSource(30);
        var actBlocked = async () => await asyncLock.LockAsync(cts.Token);
        await actBlocked.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void VKBufferPool_ShouldRentReturnAndScopeSpanLength()
    {
        var rented = VKBufferPool.Rent(128);
        rented.Length.Should().BeGreaterThanOrEqualTo(128);
        VKBufferPool.Return(rented, clearArray: true);

        var observedLength = 0;
        VKBufferPool.Use(64, span =>
        {
            observedLength = span.Length;
            span[0] = 0xAB;
        });

        observedLength.Should().Be(64);
    }

    [Fact]
    public void VKActivityEnricher_ShouldEnrichActiveActivityAndReturnTraceId()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            VKActivityEnricher.GetTraceId().Should().BeNull();
            VKActivityEnricher.EnrichCurrentActivity("k", "v"); // no-op when null

            using var activity = new Activity("test-op");
            activity.Start();
            VKActivityEnricher.EnrichCurrentActivity("tenant", "t1");

            activity.GetTagItem("tenant").Should().Be("t1");
            VKActivityEnricher.GetTraceId().Should().Be(activity.TraceId.ToHexString());
            VKInfrastructureDiagnosticsConstants.ActivitySourceName.Should().Be("VK.Blocks.Infrastructure");
            VKInfrastructureDiagnosticsConstants.MeterName.Should().Be("VK.Blocks.Infrastructure");
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public void VKConfigurationBinderAndExtensions_ShouldBindMergeAndTransformOptions()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SampleOptions:Endpoint"] = "https://local.example",
                ["SampleOptions:TimeoutSeconds"] = "0"
            })
            .Build();

        var section = config.GetSection(MergeableOptions.SectionName);
        var globalDefaults = new MergeableOptions
        {
            Endpoint = "https://global.example",
            TimeoutSeconds = 30,
            Enabled = true
        };

        var merged = VKConfigurationBinder.BindAndMerge(section, globalDefaults);
        merged.Endpoint.Should().Be("https://local.example");
        merged.TimeoutSeconds.Should().Be(30);
        merged.Enabled.Should().BeTrue();

        var services = new ServiceCollection();
        var registered = services.AddVKInfrastructureOptions<MergeableOptions>(
            config,
            opt => new MergeableOptions
            {
                Endpoint = opt.Endpoint,
                TimeoutSeconds = 60,
                Enabled = true
            });

        registered.Endpoint.Should().Be("https://local.example");
        registered.TimeoutSeconds.Should().Be(60);
        registered.Enabled.Should().BeTrue();
    }
}
