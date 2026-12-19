using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VK.Blocks.AI.Cortex.IntegrationTests.Fixtures;
using VK.Blocks.AI.Eidos;
using VK.Blocks.AI.MEAI;
using VK.Blocks.AI.MEAI.Google;
using VK.Blocks.AI.MEAI.OpenAI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Synapse;
using VK.Blocks.Core;
using VK.Blocks.Resilience;

namespace VK.Blocks.AI.Cortex.IntegrationTests.Cognition.Intent.Fixtures;

internal sealed class IntentPipelineTestHost<TIntent> : IAsyncDisposable
    where TIntent : class, IVKIntentContract<TIntent>
{
    private readonly ServiceProvider _serviceProvider;

    private IntentPipelineTestHost(
        ServiceProvider serviceProvider,
        VKFakeTimeProvider timeProvider,
        VKFakeGuidGenerator guidGenerator,
        VKRecordingHttpMessageHandler httpHandler,
        TestIntentTurnApplier<TIntent> applier)
    {
        _serviceProvider = serviceProvider;
        TimeProvider = timeProvider;
        GuidGenerator = guidGenerator;
        HttpHandler = httpHandler;
        Applier = applier;
    }

    public VKFakeTimeProvider TimeProvider { get; }

    public VKFakeGuidGenerator GuidGenerator { get; }

    public VKRecordingHttpMessageHandler HttpHandler { get; }

    public TestIntentTurnApplier<TIntent> Applier { get; }

    public static IntentPipelineTestHost<TIntent> Create(
        Func<VKIntentOptions, VKIntentOptions>? intentTransform = null,
        IReadOnlyList<VKAIConnection>? synapseConnections = null,
        bool includeSynapse = true,
        bool includeDecisionEngine = true,
        bool configureGoogleProvider = true,
        bool configureOpenAIProvider = true,
        string defaultProvider = "google",
        bool registerTestApplier = true,
        bool useFakeHttpHandler = true)
    {
        var timeProvider = new VKFakeTimeProvider();
        var guidGenerator = new VKFakeGuidGenerator();
        var httpHandler = new VKRecordingHttpMessageHandler(timeProvider);
        var applier = new TestIntentTurnApplier<TIntent>();
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);

        services.AddVKCoreBlock(configuration);
        services.AddVKResilienceBlock(configuration);
        services.AddVKAIBlock(configuration).AddVKAIDefaultFeatures();

        if (includeSynapse)
        {
            var hasCustomConnections = synapseConnections is { Count: > 0 };
            VKAIConnection[] connections = hasCustomConnections
                ? [.. synapseConnections!]
                : [
                    new VKAIConnection
                    {
                        Id = "google-decisions",
                        Name = "Google Decisions",
                        Provider = VKAIProviderType.Google,
                        ModelId = VKAIModelIds.Google.GeminiDecision1,
                        Endpoint = "https://google.test",
                        Enabled = true
                    },
                    new VKAIConnection
                    {
                        Id = "google-chat",
                        Name = "Google Chat",
                        Provider = VKAIProviderType.Google,
                        ModelId = VKAIModelIds.Google.Gemini38Flash,
                        Endpoint = "https://google.test",
                        Enabled = true
                    }
                ];

            var synapseBuilder = services.AddVKAISynapseBlock(configuration).AddVKAISynapseDefaultFeatures();
            if (hasCustomConnections)
            {
                var candidateIds = connections.Select(static c => c.Id).ToArray();
                var profiles = new List<VKAIProfile>
                {
                    new()
                    {
                        Name = "default",
                        CandidateConnectionIds = candidateIds,
                        AllowCrossProviderFailover = true
                    },
                    new()
                    {
                        Name = "fast",
                        CandidateConnectionIds = candidateIds,
                        AllowCrossProviderFailover = true
                    }
                };

                foreach (var modelGroup in connections
                    .Where(static c => !string.IsNullOrWhiteSpace(c.ModelId))
                    .GroupBy(static c => c.ModelId!, StringComparer.OrdinalIgnoreCase))
                {
                    profiles.Add(new VKAIProfile
                    {
                        Name = modelGroup.Key,
                        CandidateConnectionIds = modelGroup.Select(static c => c.Id).ToArray(),
                        AllowCrossProviderFailover = true
                    });
                }

                synapseBuilder.AddVKRouting(r => r with
                {
                    Enabled = true,
                    Profiles = profiles
                });
            }

            services.Replace(ServiceDescriptor.Singleton<IVKAIConnectionStore>(new TestAIConnectionStore(connections)));
        }

        var meaiBuilder = services.AddVKAIMEAIBlock(configuration, o =>
        {
            var settings = new Dictionary<string, VKAIMEAIProviderSettings>(o.ProviderSettings, StringComparer.OrdinalIgnoreCase);
            if (!configureGoogleProvider)
            {
                settings.Remove("google");
            }

            if (!configureOpenAIProvider)
            {
                settings.Remove("openai");
            }

            return o with
            {
                DefaultProvider = defaultProvider,
                ProviderSettings = settings
            };
        });

        meaiBuilder.AddVKAIMEAIDefaultFeatures().AddGoogle().AddOpenAI();

        if (!includeDecisionEngine)
        {
            services.RemoveAll<IVKDecisionEngine>();
        }

        if (!configureGoogleProvider && !configureOpenAIProvider)
        {
            services.Replace(ServiceDescriptor.Scoped<IVKChatEngine, UnconfiguredTestChatEngine>());
        }

        services.AddVKAIEidosBlock(configuration).AddVKAIEidosDefaultFeatures();
        services.AddVKAIPsycheBlock(configuration).AddVKAIPsycheDefaultFeatures();

        services.AddVKAICortexBlock(configuration)
            .AddVKIntent<TIntent>(intentTransform);

        if (registerTestApplier)
        {
            services.AddSingleton(applier);
            services.AddSingleton<IVKIntentTurnApplier<TIntent>>(applier);
        }

        services.ReplaceTimeProvider(timeProvider);
        services.ReplaceFakeGuidGenerator(guidGenerator);

        if (useFakeHttpHandler)
        {
            services.AddHttpClient(VKAIMEAIDiagnosticsConstants.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => httpHandler);

            foreach (VKAIProviderType provider in Enum.GetValues<VKAIProviderType>())
            {
                services.AddHttpClient(VKAIMEAIDiagnosticsConstants.GetHttpClientName(provider))
                    .ConfigurePrimaryHttpMessageHandler(() => httpHandler);
            }
        }

        var providerInstance = services.BuildServiceProvider();
        return new IntentPipelineTestHost<TIntent>(providerInstance, timeProvider, guidGenerator, httpHandler, applier);
    }

    public AsyncServiceScope CreateAsyncScope() => _serviceProvider.CreateAsyncScope();

    public static IVKPsychePipelineStage ResolveIntentStage(IServiceProvider scopedServices)
        => scopedServices.GetServices<IVKPsychePipelineStage>()
            .Single(static s => string.Equals(s.StageName, "Intent", StringComparison.Ordinal));

    public VKPsycheContext CreatePsycheContext(
        IServiceProvider scopedServices,
        string userInput,
        bool weaveOnly = false,
        bool sandbox = false)
    {
        var sessionId = new VKSessionId(GuidGenerator.Create());
        var request = new VKPsycheRequest
        {
            UserInput = userInput,
            SessionId = sessionId,
            WeaveOnly = weaveOnly
        };

        var context = new VKPsycheContext
        {
            Request = request,
            CorrelationId = GuidGenerator.Create().ToString("N"),
            CreatedAt = TimeProvider.GetUtcNow(),
            Services = scopedServices
        };

        if (sandbox)
        {
            var thread = VKSessionThread.Create(sessionId, TimeProvider.GetUtcNow(), isSandbox: true);
            context.SetState(thread.Value!);
        }

        return context;
    }

    public ValueTask DisposeAsync() => _serviceProvider.DisposeAsync();
}
