using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Moq;
using VK.Blocks.Resilience.Http.Internal;
using Xunit;

namespace VK.Blocks.Resilience.UnitTests.Http;

public sealed class VKHttpClientResilienceExtensionsTests
{
    [Fact]
    public void AddVKResiliencePipeline_WhenBuilderIsNull_ThrowsArgumentNullException()
    {
        IHttpClientBuilder builder = null!;

        var act = () => builder.AddVKResiliencePipeline("test-pipeline");

        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddVKResiliencePipeline_WhenPipelineNameIsInvalid_ThrowsArgumentException(string? pipelineName)
    {
        var services = new ServiceCollection();
        var builder = services.AddHttpClient("test-client");

        var act = () => builder.AddVKResiliencePipeline(pipelineName!);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddVKResiliencePipeline_WhenValid_RegistersDelegatingHandler()
    {
        var services = new ServiceCollection();
        var registryMock = new Mock<IVKPolicyRegistry>();
        services.AddSingleton(registryMock.Object);

        var builder = services.AddHttpClient("test-client");
        var returnedBuilder = builder.AddVKResiliencePipeline("my-pipeline");

        returnedBuilder.Should().BeSameAs(builder);

        using var sp = services.BuildServiceProvider();
        var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<HttpClientFactoryOptions>>()
            .Get("test-client");

        options.HttpMessageHandlerBuilderActions.Should().NotBeEmpty();
    }

    [Fact]
    public void AddVKStandardResilienceHandler_WhenBuilderIsNull_ThrowsArgumentNullException()
    {
        IHttpClientBuilder builder = null!;

        var act = () => builder.AddVKStandardResilienceHandler();

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void AddVKStandardResilienceHandler_WhenValid_ConfiguresPipelineInRegistryAndInvokesConfigure()
    {
        var services = new ServiceCollection();
        var registryMock = new Mock<IVKPolicyRegistry>();
        var policyBuilderMock = new Mock<IVKPolicyBuilder>();
        var pipelineMock = new Mock<IVKResiliencePipeline>();

        policyBuilderMock.Setup(b => b.AddTimeout(It.IsAny<TimeSpan>())).Returns(policyBuilderMock.Object);
        policyBuilderMock.Setup(b => b.AddRetry(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<double>(), It.IsAny<bool>())).Returns(policyBuilderMock.Object);
        policyBuilderMock.Setup(b => b.AddCircuitBreaker(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<double>())).Returns(policyBuilderMock.Object);
        policyBuilderMock.Setup(b => b.Build()).Returns(pipelineMock.Object);

        registryMock
            .Setup(r => r.GetOrAddPipeline("http:standard:custom-client", It.IsAny<Func<IVKPolicyBuilder, IVKResiliencePipeline>>()))
            .Returns((string _, Func<IVKPolicyBuilder, IVKResiliencePipeline> factory) => factory(policyBuilderMock.Object));

        services.AddSingleton(registryMock.Object);

        bool configureCalled = false;
        var builder = services.AddHttpClient("default-client");
        var returnedBuilder = builder.AddVKStandardResilienceHandler("custom-client", _ => configureCalled = true);

        returnedBuilder.Should().BeSameAs(builder);

        using var sp = services.BuildServiceProvider();
        var factory = sp.GetRequiredService<IHttpMessageHandlerFactory>();
        var handler = factory.CreateHandler("default-client");

        handler.Should().NotBeNull();
        configureCalled.Should().BeTrue();
        registryMock.Verify(
            r => r.GetOrAddPipeline("http:standard:custom-client", It.IsAny<Func<IVKPolicyBuilder, IVKResiliencePipeline>>()),
            Times.Once);
    }
}
