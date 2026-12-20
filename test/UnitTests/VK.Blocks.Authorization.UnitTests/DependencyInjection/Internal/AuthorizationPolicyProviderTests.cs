using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Moq;
using VK.Blocks.Authorization.Common.DependencyInjection.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.DependencyInjection.Internal;

public sealed class AuthorizationPolicyProviderTests
{
    private readonly Mock<IVKSemanticSchemeProvider> _providerMock1;
    private readonly Mock<IVKSemanticSchemeProvider> _providerMock2;
    private readonly AuthorizationOptions _options;

    public AuthorizationPolicyProviderTests()
    {
        _providerMock1 = new Mock<IVKSemanticSchemeProvider>();
        _providerMock2 = new Mock<IVKSemanticSchemeProvider>();
        _options = new AuthorizationOptions();
    }

    [Fact]
    public void Configure_WhenProvidersHaveSchemes_ShouldAddGroupPolicies()
    {
        // Arrange
        _providerMock1.Setup(x => x.GetUserSchemes()).Returns(["Scheme1"]);
        _providerMock2.Setup(x => x.GetUserSchemes()).Returns(["Scheme1", "Scheme2"]);
        
        _providerMock1.Setup(x => x.GetServiceSchemes()).Returns(["Service1"]);
        _providerMock2.Setup(x => x.GetInternalSchemes()).Returns(["Internal1"]);

        var provider = new AuthorizationPolicyProvider([_providerMock1.Object, _providerMock2.Object]);

        // Act
        provider.Configure(_options);

        // Assert
        var userPolicy = _options.GetPolicy(VKAuthPolicies.GroupUser);
        userPolicy.Should().NotBeNull();
        userPolicy!.AuthenticationSchemes.Should().HaveCount(2).And.Contain(["Scheme1", "Scheme2"]);

        var servicePolicy = _options.GetPolicy(VKAuthPolicies.GroupService);
        servicePolicy.Should().NotBeNull();
        servicePolicy!.AuthenticationSchemes.Should().ContainSingle().Which.Should().Be("Service1");

        var internalPolicy = _options.GetPolicy(VKAuthPolicies.GroupInternal);
        internalPolicy.Should().NotBeNull();
        internalPolicy!.AuthenticationSchemes.Should().ContainSingle().Which.Should().Be("Internal1");
    }

    [Fact]
    public void Configure_WhenNoSchemesProvided_ShouldNotAddPolicies()
    {
        // Arrange
        _providerMock1.Setup(x => x.GetUserSchemes()).Returns(Enumerable.Empty<string>());
        _providerMock1.Setup(x => x.GetServiceSchemes()).Returns(Enumerable.Empty<string>());
        _providerMock1.Setup(x => x.GetInternalSchemes()).Returns(Enumerable.Empty<string>());
        _providerMock1.Setup(x => x.GetSchemesForPolicy(It.IsAny<string>())).Returns(Enumerable.Empty<string>());

        var provider = new AuthorizationPolicyProvider([_providerMock1.Object]);

        // Act
        provider.Configure(_options);

        // Assert
        _options.GetPolicy(VKAuthPolicies.GroupUser).Should().BeNull();
        _options.GetPolicy(VKAuthPolicies.GroupService).Should().BeNull();
        _options.GetPolicy(VKAuthPolicies.GroupInternal).Should().BeNull();
        _options.GetPolicy(VKAuthPolicies.Jwt).Should().BeNull();
    }

    [Fact]
    public void Configure_ShouldAddIndividualStrategyPolicies()
    {
        // Arrange
        _providerMock1.Setup(x => x.GetSchemesForPolicy(VKAuthPolicies.Jwt)).Returns(["JwtScheme"]);
        _providerMock2.Setup(x => x.GetSchemesForPolicy(VKAuthPolicies.ApiKey)).Returns(["ApiKeyScheme"]);

        var provider = new AuthorizationPolicyProvider([_providerMock1.Object, _providerMock2.Object]);

        // Act
        provider.Configure(_options);

        // Assert
        var jwtPolicy = _options.GetPolicy(VKAuthPolicies.Jwt);
        jwtPolicy.Should().NotBeNull();
        jwtPolicy!.AuthenticationSchemes.Should().ContainSingle().Which.Should().Be("JwtScheme");

        var apiKeyPolicy = _options.GetPolicy(VKAuthPolicies.ApiKey);
        apiKeyPolicy.Should().NotBeNull();
        apiKeyPolicy!.AuthenticationSchemes.Should().ContainSingle().Which.Should().Be("ApiKeyScheme");
    }
}
