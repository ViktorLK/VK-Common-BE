using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Authentication;

namespace VK.Tools.SourceGenerators.UnitTests.Authentication;

public sealed class OAuthProviderMapperGeneratorTests
{
    private const string AuthStubs = """
using System;

namespace Microsoft.Extensions.DependencyInjection
{
    public interface IServiceCollection { }
    public static class ServiceCollectionServiceExtensions
    {
        public static IServiceCollection AddKeyedScoped(this IServiceCollection services, Type serviceType, object? serviceKey, Type implementationType) => services;
    }
}

namespace VK.Blocks.Authentication
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKOAuthProviderAttribute(string provider) : Attribute
    {
        public string Provider { get; } = provider;
    }

    public interface IVKOAuthClaimsMapper { }
}
""";

    [Fact]
    public void Generate_SingleOAuthProviderMapper_CompilesCleanly()
    {
        const string source = AuthStubs + """
namespace VK.Blocks.Authentication.Providers
{
    using VK.Blocks.Authentication;
    [VKOAuthProvider("GitHub")]
    public sealed class GitHubMapper : IVKOAuthClaimsMapper { }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunAndAssertCompilesCleanly(
            source,
            assemblyName: "VK.Blocks.Authentication.UnitTests",
            extraReferences: null,
            new OAuthProviderMapperGenerator());

        runResult.GeneratedTrees.Should().HaveCount(2);
        var generated = string.Join("\n", runResult.GeneratedTrees.Select(static t => t.ToString()));
        generated.Should().Contain("AddVKOAuthGeneratedMappers");
        generated.Should().Contain("\"GitHub\"");
    }

    [Fact]
    public void Generate_DuplicateOAuthProviderKey_ReportsVK1201Warning()
    {
        const string source = AuthStubs + """
namespace VK.Blocks.Authentication.Providers
{
    using VK.Blocks.Authentication;
    [VKOAuthProvider("GitHub")]
    public sealed class GitHubMapperA : IVKOAuthClaimsMapper { }

    [VKOAuthProvider("GitHub")]
    public sealed class GitHubMapperB : IVKOAuthClaimsMapper { }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new OAuthProviderMapperGenerator(),
            assemblyName: "VK.Blocks.Authentication.UnitTests");

        runResult.Diagnostics.Should().ContainSingle(d => d.Id == "VK1201" && d.Severity == DiagnosticSeverity.Warning);
    }
}
