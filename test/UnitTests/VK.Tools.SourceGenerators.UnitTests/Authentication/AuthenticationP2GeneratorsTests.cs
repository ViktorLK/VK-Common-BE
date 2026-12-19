using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Authentication;

namespace VK.Tools.SourceGenerators.UnitTests.Authentication;

public sealed class AuthenticationP2GeneratorsTests
{
    [Fact]
    public void AuthenticationMetadataGenerator_WithAuthorizeAndAllowAnonymous_EmitsMetadataCatalog()
    {
        const string source = """
using System;

namespace Microsoft.AspNetCore.Authorization
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class AuthorizeAttribute : Attribute
    {
        public string? Policy { get; set; }
        public string? Roles { get; set; }
        public string? AuthenticationSchemes { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class AllowAnonymousAttribute : Attribute { }
}

namespace VK.Blocks.Authentication
{
    using Microsoft.AspNetCore.Authorization;

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class VKAuthGroupAttribute(string group) : AuthorizeAttribute
    {
        public string Group { get; } = group;
    }
}

namespace VK.Blocks.TestApp
{
    using Microsoft.AspNetCore.Authorization;
    using VK.Blocks.Authentication;

    [Authorize(AuthenticationSchemes = "Bearer", Roles = "Admin")]
    public sealed class AccountsController
    {
        [AllowAnonymous]
        public void Health() { }

        [VKAuthGroup("InternalOps")]
        public void Sync() { }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new AuthenticationMetadataGenerator(),
            assemblyName: "VK.Blocks.Authentication.UnitTests");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("AccountsController");
        generated.Should().Contain("Bearer");
        generated.Should().Contain("InternalOps");
    }

    [Fact]
    public void ClaimsProviderDiscoveryGenerator_WithClaimsProviderImplementation_EmitsDIExtension()
    {
        const string source = """
namespace VK.Blocks.Authentication
{
    public interface IVKClaimsProvider { }
}

namespace VK.Blocks.Authentication.Providers
{
    public sealed class TenantClaimsProvider : IVKClaimsProvider { }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new ClaimsProviderDiscoveryGenerator(),
            assemblyName: "VK.Blocks.Authentication.UnitTests");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("AddGeneratedClaimsProviders");
        generated.Should().Contain("TenantClaimsProvider");
    }
}
