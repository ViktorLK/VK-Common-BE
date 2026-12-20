using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.Authorization;

namespace VK.Tools.SourceGenerators.UnitTests.Authorization;

public sealed class AuthorizationP2GeneratorsTests
{
    [Fact]
    public void PermissionsCatalogGenerator_WithDefinitionsAndUsages_EmitsCatalogAndTypedAttributes()
    {
        const string source = """
using System;

namespace VK.Blocks.Authorization
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum)]
    public sealed class GeneratePermissionsAttribute : Attribute
    {
        public string? Prefix { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class AuthorizePermissionAttribute(string permission) : Attribute
    {
        public string Permission { get; } = permission;
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class AuthorizeRolesAttribute(params string[] roles) : Attribute
    {
        public string[] Roles { get; } = roles;
    }
}

namespace VK.Blocks.TestApp
{
    using VK.Blocks.Authorization;

    [GeneratePermissions(Prefix = "Billing")]
    public static class BillingPermissions
    {
        public const string Read = "Billing.Read";
        public const string Write = "Billing.Write";
    }

    [AuthorizePermission("Billing.Read")]
    [AuthorizeRoles("Admin", "Finance")]
    public sealed class BillingController
    {
        [AuthorizePermission("Billing.Write")]
        public void Update() { }
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new PermissionsCatalogGenerator(),
            assemblyName: "VK.Blocks.Authorization.UnitTests");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        var combined = string.Join("\n", runResult.GeneratedTrees.Select(static t => t.ToString()));
        combined.Should().Contain("Billing.Read");
        combined.Should().Contain("Billing.Write");
    }

    [Fact]
    public void PermissionHandlerGenerator_WithEnumPermissions_EmitsHandlerCode()
    {
        const string source = """
using System;

namespace VK.Blocks.Authorization
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Enum)]
    public sealed class GeneratePermissionsAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Enum)]
    public sealed class GeneratePermissionHandlerAttribute : Attribute { }
}

namespace VK.Blocks.TestApp
{
    using VK.Blocks.Authorization;

    [GeneratePermissions]
    [GeneratePermissionHandler]
    public enum DocumentPermissions
    {
        View = 1,
        Edit = 2
    }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new PermissionHandlerGenerator(),
            assemblyName: "VK.Blocks.Authorization.UnitTests");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        runResult.GeneratedTrees.Should().NotBeEmpty();
        var combined = string.Join("\n", runResult.GeneratedTrees.Select(static t => t.ToString()));
        combined.Should().Contain("DocumentPermissionProvider");
    }

    [Fact]
    public void AuthorizationHandlersGenerator_DiscoversHandlersAndEvaluators_EmitsRegistrationExtension()
    {
        const string source = """
namespace Microsoft.AspNetCore.Authorization
{
    public interface IAuthorizationHandler { }
}

namespace VK.Blocks.Authorization
{
    public interface IPermissionEvaluator { }
}

namespace VK.Blocks.TestApp
{
    using Microsoft.AspNetCore.Authorization;
    using VK.Blocks.Authorization;

    public sealed class CustomRequirementHandler : IAuthorizationHandler { }
    public sealed class CustomPermissionEvaluator : IPermissionEvaluator { }
}
""";

        var (runResult, _) = GeneratorTestHelper.RunGeneratorWithDiagnostics(
            source,
            new AuthorizationHandlersGenerator(),
            assemblyName: "VK.Blocks.Authorization.UnitTests");

        runResult.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        var generated = runResult.GeneratedTrees.Should().ContainSingle().Subject.ToString();
        generated.Should().Contain("CustomRequirementHandler");
        generated.Should().Contain("CustomPermissionEvaluator");
    }
}
