#pragma warning disable MEAI001

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VK.Blocks.AI.MEAI.Audio.Internal;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.MEAI.UnitTests.Audio.Internal;

public sealed class AudioConnectionResolutionTests
{
    [Fact]
    public async Task DefaultSpeechEngine_WhenRoutingPolicyReturnsCandidateWithCredentialRef_UsesDynamicByokKeyAndDisposesClient()
    {
        var staticClient = new Mock<ITextToSpeechClient>(MockBehavior.Strict);
        var dynamicClient = new Mock<ITextToSpeechClient>();
        var disposed = false;
        dynamicClient.Setup(c => c.Dispose()).Callback(() => disposed = true);
        dynamicClient
            .Setup(c => c.GetAudioAsync(It.IsAny<string>(), It.IsAny<TextToSpeechOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TextToSpeechResponse([new DataContent(Encoding.UTF8.GetBytes("BYOK_AUDIO"), "audio/mpeg")]));

        VKAIMEAIProviderSettings? capturedSettings = null;
        var adapter = new Mock<IVKMEAIProviderAdapter>();
        adapter.SetupGet(a => a.Provider).Returns(VKAIProviderType.Google);
        adapter.Setup(a => a.CreateTextToSpeechClient(It.IsAny<VKAIMEAIProviderSettings>(), It.IsAny<HttpClient>()))
            .Callback<VKAIMEAIProviderSettings, HttpClient>((s, _) => capturedSettings = s)
            .Returns(dynamicClient.Object);

        var routingPolicy = new Mock<IVKAIRoutingPolicy>();
        routingPolicy.SetupGet(p => p.IsNoOp).Returns(false);
        routingPolicy.Setup(p => p.DecideAsync(It.IsAny<VKAIRouteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKAIRouteDecision
            {
                Candidates =
                [
                    new VKAIRouteCandidate
                    {
                        ConnectionId = "conn-ollama",
                        Provider = "Ollama",
                        ModelId = "llama3"
                    },
                    new VKAIRouteCandidate
                    {
                        ConnectionId = "conn-google-byok",
                        Provider = "Google",
                        ModelId = "gemini-2.5-flash",
                        Endpoint = new Uri("https://custom-google.example.test/"),
                        CredentialRef = "db:conn-google-byok"
                    }
                ]
            }));

        var credResolver = new Mock<IVKAICredentialResolver>();
        credResolver.Setup(r => r.ResolveAsync(It.IsAny<VKAIScopeKey>(), "db:conn-google-byok", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKSensitiveString("byok-secret-key-123")));

        using var httpClient = new HttpClient();
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        var services = new ServiceCollection();
        services.AddSingleton(routingPolicy.Object);
        services.AddSingleton(credResolver.Object);
        services.AddSingleton(adapter.Object);
        services.AddSingleton(httpFactory.Object);

        var meaiOptions = new VKAIMEAIOptions
        {
            ChainSettings = new VKAIMEAIClientChainSettings
            {
                EnableOpenTelemetry = false,
                EnableAudit = false,
                EnablePrivacy = false
            }
        };

        using var sp = services.BuildServiceProvider();
        var engine = new DefaultSpeechEngine(
            staticClient.Object,
            sp,
            extensionsOptions: meaiOptions);

        var result = await engine.GenerateSpeechAsync("Hello BYOK", new VKSpeechArgs { Voice = "Kore" });

        result.IsSuccess.Should().BeTrue();
        capturedSettings.Should().NotBeNull();
        capturedSettings!.Provider.Should().Be(VKAIProviderType.Google);
        capturedSettings.ApiKey?.Reveal().Should().Be("byok-secret-key-123");
        capturedSettings.Endpoint.Should().Be("https://custom-google.example.test/");
        disposed.Should().BeTrue();
    }

    [Fact]
    public async Task DefaultTranscriptionEngine_WhenRoutingPolicyReturnsCandidateWithCredentialRef_UsesDynamicByokKeyAndDisposesClient()
    {
        var staticClient = new Mock<ISpeechToTextClient>(MockBehavior.Strict);
        var dynamicClient = new Mock<ISpeechToTextClient>();
        var disposed = false;
        dynamicClient.Setup(c => c.Dispose()).Callback(() => disposed = true);
        dynamicClient
            .Setup(c => c.GetTextAsync(It.IsAny<Stream>(), It.IsAny<SpeechToTextOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SpeechToTextResponse("BYOK转写成功"));

        VKAIMEAIProviderSettings? capturedSettings = null;
        var adapter = new Mock<IVKMEAIProviderAdapter>();
        adapter.SetupGet(a => a.Provider).Returns(VKAIProviderType.Google);
        adapter.Setup(a => a.CreateSpeechToTextClient(It.IsAny<VKAIMEAIProviderSettings>(), It.IsAny<HttpClient>()))
            .Callback<VKAIMEAIProviderSettings, HttpClient>((s, _) => capturedSettings = s)
            .Returns(dynamicClient.Object);

        var routingPolicy = new Mock<IVKAIRoutingPolicy>();
        routingPolicy.SetupGet(p => p.IsNoOp).Returns(false);
        routingPolicy.Setup(p => p.DecideAsync(It.IsAny<VKAIRouteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKAIRouteDecision
            {
                Candidates =
                [
                    new VKAIRouteCandidate
                    {
                        ConnectionId = "conn-google-stt",
                        Provider = "Google",
                        ModelId = "gemini-2.5-flash",
                        CredentialRef = "db:conn-google-stt"
                    }
                ]
            }));

        var credResolver = new Mock<IVKAICredentialResolver>();
        credResolver.Setup(r => r.ResolveAsync(It.IsAny<VKAIScopeKey>(), "db:conn-google-stt", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKSensitiveString("byok-stt-key-456")));

        using var httpClient = new HttpClient();
        var httpFactory = new Mock<IHttpClientFactory>();
        httpFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        var services = new ServiceCollection();
        services.AddSingleton(routingPolicy.Object);
        services.AddSingleton(credResolver.Object);
        services.AddSingleton(adapter.Object);
        services.AddSingleton(httpFactory.Object);

        var meaiOptions = new VKAIMEAIOptions
        {
            ChainSettings = new VKAIMEAIClientChainSettings
            {
                EnableOpenTelemetry = false,
                EnableAudit = false,
                EnablePrivacy = false
            }
        };

        using var sp = services.BuildServiceProvider();
        var engine = new DefaultTranscriptionEngine(
            staticClient.Object,
            sp,
            extensionsOptions: meaiOptions);

        using var audioStream = new MemoryStream([1, 2, 3, 4]);
        var result = await engine.TranscribeDetailedAsync(audioStream, new VKTranscriptionArgs { Language = "zh" });

        result.IsSuccess.Should().BeTrue();
        result.Value!.Text.Should().Be("BYOK转写成功");
        capturedSettings.Should().NotBeNull();
        capturedSettings!.ApiKey?.Reveal().Should().Be("byok-stt-key-456");
        disposed.Should().BeTrue();
    }

    [Fact]
    public async Task DefaultSpeechEngine_WhenCredentialResolutionFails_ReturnsFailureAndDoesNotFallbackToStaticClient()
    {
        var staticClient = new Mock<ITextToSpeechClient>(MockBehavior.Strict);
        var adapter = new Mock<IVKMEAIProviderAdapter>();
        adapter.SetupGet(a => a.Provider).Returns(VKAIProviderType.Google);

        var routingPolicy = new Mock<IVKAIRoutingPolicy>();
        routingPolicy.SetupGet(p => p.IsNoOp).Returns(false);
        routingPolicy.Setup(p => p.DecideAsync(It.IsAny<VKAIRouteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKAIRouteDecision
            {
                Candidates =
                [
                    new VKAIRouteCandidate
                    {
                        ConnectionId = "conn-bad",
                        Provider = "Google",
                        ModelId = "gemini-2.5-flash",
                        CredentialRef = "db:conn-bad"
                    }
                ]
            }));

        var credResolver = new Mock<IVKAICredentialResolver>();
        credResolver.Setup(r => r.ResolveAsync(It.IsAny<VKAIScopeKey>(), "db:conn-bad", It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Failure<VKSensitiveString>(VKAIErrors.AuthenticationFailed));

        var services = new ServiceCollection();
        services.AddSingleton(routingPolicy.Object);
        services.AddSingleton(credResolver.Object);
        services.AddSingleton(adapter.Object);

        using var sp = services.BuildServiceProvider();
        var engine = new DefaultSpeechEngine(staticClient.Object, sp);

        var result = await engine.GenerateSpeechAsync("Should fail");

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task DefaultSpeechEngine_WhenRoutingPolicyReturnsNoCandidates_FallsBackToStaticClient()
    {
        var staticClient = new Mock<ITextToSpeechClient>();
        staticClient
            .Setup(c => c.GetAudioAsync(It.IsAny<string>(), It.IsAny<TextToSpeechOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TextToSpeechResponse([new DataContent(Encoding.UTF8.GetBytes("STATIC_AUDIO"), "audio/mpeg")]));

        var routingPolicy = new Mock<IVKAIRoutingPolicy>();
        routingPolicy.SetupGet(p => p.IsNoOp).Returns(false);
        routingPolicy.Setup(p => p.DecideAsync(It.IsAny<VKAIRouteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult.Success(new VKAIRouteDecision { Candidates = [] }));

        var services = new ServiceCollection();
        services.AddSingleton(routingPolicy.Object);

        using var sp = services.BuildServiceProvider();
        var engine = new DefaultSpeechEngine(staticClient.Object, sp);

        var result = await engine.GenerateSpeechAsync("Fallback test");

        result.IsSuccess.Should().BeTrue();
        staticClient.Verify(
            c => c.GetAudioAsync("Fallback test", It.IsAny<TextToSpeechOptions?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
