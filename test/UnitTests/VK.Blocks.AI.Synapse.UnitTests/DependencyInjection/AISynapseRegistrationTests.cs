using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Common.DependencyInjection.Internal;
using VK.Blocks.AI.Synapse.Common.Diagnostics.Internal;
using VK.Blocks.AI.Synapse.Cost.Internal;
using VK.Blocks.AI.Synapse.Quota.Internal;
using VK.Blocks.AI.Synapse.Resilience.Internal;
using VK.Blocks.AI.Synapse.Routing.Internal;
using VK.Blocks.AI.Synapse.Security.Internal;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Synapse.UnitTests.DependencyInjection;

public sealed class AISynapseRegistrationTests
{
    private static (ServiceCollection Services, IConfiguration Config) CreateBaseServices()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddVKCoreBlock(config);
        services.AddVKResilienceBlock(config);
        services.AddVKAIBlock(config);
        services.AddSingleton(Moq.Mock.Of<IVKAIModelCatalog>());
        return (services, config);
    }

    [Fact]
    public void AddVKAISynapseBlock_RegistersAllFeaturesAndReplacesAINoOpDefaults()
    {
        var (services, config) = CreateBaseServices();
        services.AddVKAISynapseBlock(config)
            .AddVKAIResilience()
            .AddVKCost()
            .AddVKQuota()
            .AddVKSecurity()
            .AddVKRouting(opts => opts with
            {
                Enabled = true,
                MaxFallbackAttempts = 2,
                Profiles = [new VKAIProfile { Name = "default", CandidateConnectionIds = ["c1"] }]
            });

        using var sp = services.BuildServiceProvider();

        sp.GetRequiredService<IVKAIRoutingPolicy>().Should().BeOfType<DefaultAIRoutingPolicy>();
        sp.GetRequiredService<IVKAIInvocationObserver>().Should().BeOfType<DefaultAIInvocationObserver>();
        sp.GetRequiredService<IVKAIConnectionStore>().Should().BeOfType<InMemoryAIConnectionStore>();
        sp.GetRequiredService<IVKAIRouter>().Should().BeOfType<DefaultAIRouter>();
        sp.GetRequiredService<IVKAIProviderPool>().Should().BeOfType<DefaultAIProviderPool>();
        sp.GetRequiredService<IVKAIAffinityPinStore>().Should().BeOfType<InMemoryAffinityPinStore>();
        sp.GetRequiredService<IVKAIRateLimiter>().Should().BeOfType<DefaultAIRateLimiter>();
        sp.GetRequiredService<IVKAITokenBudgetManager>().Should().BeOfType<DefaultAITokenBudgetManager>();
        sp.GetRequiredService<IVKAIMetricsCollector>().Should().BeOfType<DefaultAIMetricsCollector>();
        sp.GetRequiredService<IVKAIProviderTracker>().Should().BeOfType<DefaultAIProviderTracker>();
        sp.GetRequiredService<IVKAICumulativeQuotaStore>().Should().BeOfType<InMemoryCumulativeQuotaStore>();
        sp.GetRequiredService<IVKAIPriceSource>().Should().BeOfType<ConfigurationAIPriceSource>();
        sp.GetRequiredService<IVKAICostCalculator>().Should().BeOfType<DefaultAICostCalculator>();
        sp.GetRequiredService<IVKAICostLedger>().Should().BeOfType<InMemoryAICostLedger>();
        sp.GetRequiredService<IVKAIFailurePolicy>().Should().BeOfType<DefaultAIFailurePolicy>();
        sp.GetRequiredService<IVKConnectionValidator>().Should().BeOfType<DefaultConnectionValidator>();
        sp.GetRequiredService<IVKAICredentialResolver>().Should().BeOfType<ConfigurationAICredentialResolver>();
    }

    [Fact]
    public void AddVKAISynapseBlock_WhenRoutingDisabled_KeepsObserverAndDoesNotOverrideRoutingPolicy()
    {
        var (services, config) = CreateBaseServices();
        services.AddVKAISynapseBlock(config)
            .AddVKAIResilience()
            .AddVKCost()
            .AddVKQuota()
            .AddVKSecurity()
            .AddVKRouting(opts => opts with { Enabled = false });

        using var sp = services.BuildServiceProvider();

        sp.GetRequiredService<IVKAIInvocationObserver>().Should().BeOfType<DefaultAIInvocationObserver>();
        sp.GetService<IVKAIRoutingPolicy>().Should().BeNull();
    }

    [Fact]
    public void ReplaceContractFallbackOrAdd_PreservesHostCustomImplementation()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IVKAIRoutingPolicy, CustomRoutingPolicy>();

        services.ReplaceContractFallbackOrAdd<IVKAIRoutingPolicy, DefaultAIRoutingPolicy>(ServiceLifetime.Singleton);

        services.Single(s => s.ServiceType == typeof(IVKAIRoutingPolicy))
            .ImplementationType.Should().Be(typeof(CustomRoutingPolicy));
    }

    [Fact]
    public void VKAISynapseBuilderExtensions_OverridesAllSupportedServices()
    {
        var (services, config) = CreateBaseServices();
        var builder = services.AddVKAISynapseBlock(config)
            .AddVKAIResilience()
            .AddVKCost()
            .AddVKQuota()
            .AddVKSecurity()
            .AddVKRouting(opts => opts with
            {
                Enabled = true,
                Profiles = [new VKAIProfile { Name = "default", CandidateConnectionIds = ["c1"] }]
            });

        builder
            .OverrideConnectionStore<InMemoryAIConnectionStore>()
            .OverrideAffinityPinStore<InMemoryAffinityPinStore>()
            .OverrideRoutingPolicy<CustomRoutingPolicy>()
            .OverrideCumulativeQuotaStore<InMemoryCumulativeQuotaStore>()
            .OverrideTokenBudgetManager<DefaultAITokenBudgetManager>()
            .OverrideRateLimiter<DefaultAIRateLimiter>()
            .OverrideCostLedger<InMemoryAICostLedger>()
            .OverridePriceSource<ConfigurationAIPriceSource>()
            .OverrideCostCalculator<DefaultAICostCalculator>()
            .OverrideCredentialResolver<ConfigurationAICredentialResolver>()
            .OverrideConnectionValidator<DefaultConnectionValidator>()
            .OverrideFailurePolicy<DefaultAIFailurePolicy>();

        using var sp = services.BuildServiceProvider();
        sp.GetRequiredService<IVKAIRoutingPolicy>().Should().BeOfType<CustomRoutingPolicy>();
    }

    [Fact]
    public void FeatureValidators_ValidateRoutingQuotaResilienceAndSecurityOptions()
    {
        var (services, config) = CreateBaseServices();
        services.AddVKAISynapseBlock(config)
            .AddVKAIResilience()
            .AddVKCost()
            .AddVKQuota()
            .AddVKSecurity()
            .AddVKRouting();
        using var sp = services.BuildServiceProvider();

        // RoutingFeature validator
        var routingValidator = sp.GetRequiredService<IValidateOptions<VKRoutingOptions>>();
        routingValidator.Validate(null, new VKRoutingOptions { Enabled = false }).Succeeded.Should().BeTrue();

        var invalidRouting = routingValidator.Validate(null, new VKRoutingOptions
        {
            Enabled = true,
            MaxFallbackAttempts = 0,
            Profiles = []
        });
        invalidRouting.Failed.Should().BeTrue();

        var badProfiles = routingValidator.Validate(null, new VKRoutingOptions
        {
            Enabled = true,
            MaxFallbackAttempts = 2,
            Profiles =
            [
                new VKAIProfile { Name = "", CandidateConnectionIds = [] },
                new VKAIProfile { Name = "self", CandidateConnectionIds = ["c1"], FallbackProfileName = "self" },
                new VKAIProfile { Name = "orphan", CandidateConnectionIds = ["c1"], FallbackProfileName = "unknown" }
            ]
        });
        badProfiles.Failed.Should().BeTrue();
        badProfiles.FailureMessage.Should().Contain("non-empty Name")
            .And.Contain("at least one candidate connection ID")
            .And.Contain("cannot reference itself")
            .And.Contain("unknown FallbackProfileName");

        // QuotaFeature validator
        var quotaValidator = sp.GetRequiredService<IValidateOptions<VKQuotaOptions>>();
        quotaValidator.Validate(null, new VKQuotaOptions { DefaultMaxConcurrency = 0 }).Failed.Should().BeTrue();
        quotaValidator.Validate(null, new VKQuotaOptions { DefaultMaxConcurrency = 5 }).Succeeded.Should().BeTrue();

        // AIResilienceFeature validator
        var resValidator = sp.GetRequiredService<IValidateOptions<VKAIResilienceOptions>>();
        var badRes = resValidator.Validate(null, new VKAIResilienceOptions
        {
            ProviderCooldown = TimeSpan.Zero,
            CircuitBreakerFailureThreshold = 0,
            SlowCallMinimumThroughput = 0,
            SlowTtftThreshold = TimeSpan.Zero
        });
        badRes.Failed.Should().BeTrue();
        badRes.FailureMessage.Should().Contain("ProviderCooldown")
            .And.Contain("CircuitBreakerFailureThreshold")
            .And.Contain("SlowCallMinimumThroughput")
            .And.Contain("SlowTtftThreshold");
        resValidator.Validate(null, new VKAIResilienceOptions()).Succeeded.Should().BeTrue();

        // SecurityFeature validator
        var secValidator = sp.GetRequiredService<IValidateOptions<VKSecurityOptions>>();
        secValidator.Validate(null, new VKSecurityOptions { PlatformCredentialPrefix = "   " }).Failed.Should().BeTrue();
        secValidator.Validate(null, new VKSecurityOptions { PlatformCredentialPrefix = "platform:" }).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void AISynapseDiagnostics_StartActivity_DoesNotThrow()
    {
        using var activity = AISynapseDiagnostics.StartActivity("synapse.test");
        AISynapseDiagnostics.RecordTokensAndCost("OpenAI", "gpt-4o", 0, 0);
        AISynapseDiagnostics.RecordTokensAndCost("OpenAI", "gpt-4o", 100, 0.01);
    }

    private sealed class CustomRoutingPolicy : IVKAIRoutingPolicy
    {
        public bool IsNoOp => false;

        public ValueTask<VKResult<VKAIRouteDecision>> DecideAsync(VKAIRouteRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(VKResult.Failure<VKAIRouteDecision>(VKAISynapseErrors.NoAvailableProvider));

        public ValueTask<VKResult<VKAIRouteSelection>> SelectCandidateAsync(VKAIRouteRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(VKResult.Failure<VKAIRouteSelection>(VKAISynapseErrors.NoAvailableProvider));

        public ValueTask<VKResult<VKAIRouteSelection>> SelectNextCandidateAsync(VKAIFailoverRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(VKResult.Failure<VKAIRouteSelection>(VKAISynapseErrors.NoAvailableProvider));
    }
}
