using System;
using VK.Tools.SourceGenerators;
using VK.Tools.SourceGenerators.Authorization;
using VK.Tools.SourceGenerators.Observability;
using VK.Tools.SourceGenerators.Utilities;
using VK.Tools.SourceGenerators.Validation;

namespace VK.Tools.SourceGenerators.UnitTests.Utilities;

/// <summary>
/// Unit tests for <see cref="VKBlockGeneratorGuard"/> to ensure generators only run
/// in appropriate assemblies.
/// </summary>
public sealed class GeneratorGuardTests
{
    [Theory]
    [InlineData(typeof(VKBlockDiagnosticsGenerator), "VK.Blocks.TestAssembly", true)]
    [InlineData(typeof(VKBlockDiagnosticsGenerator), "VK.Blocks.Authorization", true)] // Global module
    [InlineData(typeof(VKValidatorGenerator), "VK.Blocks.TestAssembly", true)] // Global module (Validation)
    [InlineData(typeof(VKValidatorGenerator), "VK.Blocks.Validation", true)]
    [InlineData(typeof(AuthorizationMetadataGenerator), "VK.Blocks.TestAssembly", false)] // Unrelated test assembly
    [InlineData(typeof(AuthorizationMetadataGenerator), "VK.Tools.SourceGenerators.UnitTests", true)] // SG test allowance
    [InlineData(typeof(AuthorizationMetadataGenerator), "VK.Blocks.Authorization.UnitTests", true)] // Module test allowance
    [InlineData(typeof(AuthorizationMetadataGenerator), "VK.Blocks.Authorization", true)] // Internal module
    [InlineData(typeof(AuthorizationMetadataGenerator), "OtherAssembly", false)]
    public void ShouldExecute_ValidatesCorrectly(Type generatorType, string assemblyName, bool expected)
    {
        // Act
        var result = VKBlockGeneratorGuard.ShouldExecute(generatorType, assemblyName);

        // Assert
        Assert.Equal(expected, result);
    }
}





