using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using VK.Tools.SourceGenerators.AI;
using VK.Tools.SourceGenerators.Authentication;
using VK.Tools.SourceGenerators.Authorization;
using VK.Tools.SourceGenerators.DependencyInjection;
using VK.Tools.SourceGenerators.Diagnostics;
using VK.Tools.SourceGenerators.Domain;
using VK.Tools.SourceGenerators.Observability;
using VK.Tools.SourceGenerators.Validation;

namespace VK.Tools.SourceGenerators.UnitTests;

/// <summary>
/// Guardrail suite ensuring incremental generators remain cached across unrelated edits
/// (preventing accidental ISymbol / SyntaxNode / Compilation leaks in incremental pipelines).
/// </summary>
public sealed class IncrementalCachingTests
{
    public static IEnumerable<object[]> IncrementalGenerators()
    {
        yield return
        [
            new VKBlockMarkerGenerator(),
            "VK.Blocks.Sample",
            true,
            """
using System;
using System.Collections.Generic;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

public sealed partial class VKCacheBlock : IVKBlockMarker
{
    public string Identifier => "VK.Blocks.Cache";
    public string Version => "1.0.0";
    public IReadOnlyList<IVKBlockMarker> Dependencies => Array.Empty<IVKBlockMarker>();
    public string ActivitySourceName => "VK.Blocks.Cache";
    public string MeterName => "VK.Blocks.Cache";
}
"""
        ];

        yield return
        [
            new VKBlockGenerator(),
            "VK.Blocks.Sample",
            true,
            """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKCacheBlock;

public sealed partial record VKCacheOptions : IVKBlockOptions;
"""
        ];

        yield return
        [
            new VKBlockDiagnosticsGenerator(),
            "VK.Blocks.Sample",
            true,
            """
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKAppDiagnostics("CacheApp", Version = "1.0.0")]
public sealed partial class CacheAppDiagnostics;
"""
        ];

        yield return
        [
            new VKStronglyTypedIdGenerator(),
            "VK.Blocks.Sample",
            true,
            """
using System;
using VK.Blocks.Core;

namespace VK.Blocks.Sample;

[VKStronglyTypedId]
public readonly partial record struct CacheId;
"""
        ];

        yield return
        [
            new ErrorCatalogGenerator(),
            "VK.Blocks.TestAssembly",
            false,
            """
using VK.Blocks.Core.Results;

namespace VK.Blocks.Sample.Errors
{
    public static class SampleErrors
    {
        public static readonly VKError SampleFail = new("Sample.Fail", "Failure");
    }
}

namespace VK.Blocks.Core.Results
{
    public enum VKErrorType { Failure = 1 }
    public sealed record VKError(string Code, string Description, VKErrorType Type = VKErrorType.Failure);
}
"""
        ];

        yield return
        [
            new EnumPolicyGenerator(),
            "VK.Blocks.Authorization.UnitTests",
            false,
            """
using System;

namespace VK.Blocks.Authorization.Features.DynamicPolicies.Metadata
{
    public enum AuthorizationOperator { Equals = 0 }
    [AttributeUsage(AttributeTargets.Enum)]
    public sealed class GeneratePolicyAttribute : Attribute
    {
        public AuthorizationOperator Operator { get; set; } = AuthorizationOperator.Equals;
    }
}

namespace VK.Blocks.TestApp
{
    using VK.Blocks.Authorization.Features.DynamicPolicies.Metadata;
    [GeneratePolicy]
    public enum UserRole { Admin = 1 }
}
"""
        ];

        yield return
        [
            new OAuthProviderMapperGenerator(),
            "VK.Blocks.Authentication.UnitTests",
            false,
            """
using System;
namespace VK.Blocks.Authentication
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class VKOAuthProviderAttribute(string provider) : Attribute { }
    public interface IVKOAuthClaimsMapper { }
}
namespace VK.Blocks.Authentication.Providers
{
    using VK.Blocks.Authentication;
    [VKOAuthProvider("GitHub")]
    public sealed class GitHubMapper : IVKOAuthClaimsMapper { }
}
"""
        ];

        yield return
        [
            new MinimumRankGenerator(),
            "VK.Blocks.Authorization.UnitTests",
            false,
            """
using System;
namespace VK.Blocks.Authorization
{
    [AttributeUsage(AttributeTargets.Enum)]
    public sealed class VKGenerateRankAuthorizeAttribute : Attribute { }
    [VKGenerateRankAuthorize]
    public enum RankLevel { Junior = 0, Senior = 1 }
}
"""
        ];

        yield return
        [
            new AuthorizationMetadataGenerator(),
            "VK.Blocks.Authorization.UnitTests",
            false,
            """
using System;
namespace VK.Blocks.Authorization.Attributes
{
    public interface IAuthorizationRequirementData { }
}
namespace VK.Blocks.TestApp
{
    using VK.Blocks.Authorization.Attributes;
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class AuthorizePermissionAttribute(string p) : Attribute, IAuthorizationRequirementData { }
    [AuthorizePermission("Users.Read")]
    public sealed class UsersController { }
}
"""
        ];

        yield return
        [
            new VKValidatorGenerator(),
            "VK.Blocks.Sample",
            true,
            """
using System.ComponentModel.DataAnnotations;
using VK.Blocks.Validation;
namespace VK.Blocks.Sample;
[VKValidate]
public sealed class CacheRequest
{
    [Required]
    public string Name { get; set; } = string.Empty;
}
"""
        ];

        yield return
        [
            new VKIntentContractGenerator(),
            "VK.Blocks.AI.Cortex",
            false,
            """
using System;
namespace VK.Blocks.AI.Cortex
{
    public enum VKIntentKind { YesNo = 0 }
    public enum VKIntentRole { None = 0 }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class VKIntentContractAttribute : Attribute;
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class VKIntentQuestionAttribute(VKIntentKind kind) : Attribute
    {
        public VKIntentRole Role { get; set; } = VKIntentRole.None;
        public double MinConfidence { get; set; } = 0.5;
        public string Instructions { get; set; } = string.Empty;
    }
    public interface IVKIntentContract<TSelf> where TSelf : class, IVKIntentContract<TSelf>;
    [VKIntentContract]
    public sealed partial record SampleIntent : IVKIntentContract<SampleIntent>
    {
        [VKIntentQuestion(VKIntentKind.YesNo, Instructions = "Reply?")]
        public bool ShouldReply { get; init; }
    }
}
"""
        ];

        yield return
        [
            new VKFeatureGenerator(),
            "VK.Blocks.Sample",
            true,
            """
using VK.Blocks.Core;
namespace VK.Blocks.Sample;
[VKBlockMarker(Dependencies = [typeof(VKCoreBlock)])]
public sealed partial class VKCacheBlock;
public sealed partial record VKCacheOptions : IVKBlockOptions;
[VKFeature(typeof(VKCacheBlock), OptionsType = typeof(VKCacheItemOptions), ArgsGenerationMode = VKArgsGenerationMode.Implicit)]
internal sealed partial class CacheItemFeature;
public sealed partial record VKCacheItemOptions : IVKBlockOptions
{
    public bool Enabled { get; init; } = true;
    public int MaxEntries { get; init; } = 64;
}
"""
        ];

        yield return
        [
            new VKAIToolGenerator(),
            "VK.Blocks.Sample",
            false,
            """
using System;
namespace VK.Blocks.AI
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class VKAIToolAttribute(string name, string description) : Attribute { }
}
namespace VK.Blocks.Sample
{
    using VK.Blocks.AI;
    public static class SampleTools
    {
        [VKAITool("ping", "Returns pong")]
        public static string Ping(string input) => input;
    }
}
"""
        ];

        yield return
        [
            new PermissionHandlerGenerator(),
            "VK.Blocks.Authorization.UnitTests",
            false,
            """
using System;
namespace VK.Blocks.Authorization
{
    [AttributeUsage(AttributeTargets.Enum)]
    public sealed class GeneratePermissionsAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Enum)]
    public sealed class GeneratePermissionHandlerAttribute : Attribute { }
    [GeneratePermissions]
    [GeneratePermissionHandler]
    public enum CachePermissions { Read = 1 }
}
"""
        ];

        yield return
        [
            new AuthorizationHandlersGenerator(),
            "VK.Blocks.Authorization.UnitTests",
            false,
            """
namespace Microsoft.AspNetCore.Authorization { public interface IAuthorizationHandler { } }
namespace VK.Blocks.TestApp
{
    using Microsoft.AspNetCore.Authorization;
    public sealed class SampleHandler : IAuthorizationHandler { }
}
"""
        ];

        yield return
        [
            new ClaimsProviderDiscoveryGenerator(),
            "VK.Blocks.Authentication.UnitTests",
            false,
            """
namespace VK.Blocks.Authentication { public interface IVKClaimsProvider { } }
namespace VK.Blocks.TestApp
{
    using VK.Blocks.Authentication;
    public sealed class SampleClaimsProvider : IVKClaimsProvider { }
}
"""
        ];
    }

    [Theory]
    [MemberData(nameof(IncrementalGenerators))]
    public void Generator_UnrelatedSyntaxTreeEdit_RemainsCached(
        IIncrementalGenerator generator,
        string assemblyName,
        bool useCoreRefs,
        string source)
    {
        GeneratorTestHelper.RunIncrementalAndAssertCached(
            source,
            generator,
            assemblyName: assemblyName,
            extraReferences: useCoreRefs ? GeneratorTestHelper.CoreReferences : null);
    }

}
