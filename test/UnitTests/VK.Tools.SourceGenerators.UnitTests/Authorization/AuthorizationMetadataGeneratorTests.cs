using VK.Tools.SourceGenerators;

namespace VK.Tools.SourceGenerators.UnitTests.Authorization;

public sealed class AuthorizationMetadataGeneratorTests
{
    [Fact]
    public Task Verify_AuthorizationMetadata_GeneratedCode()
    {
        // Arrange
        const string source = """
using System;

namespace VK.Blocks.Authorization.Attributes
{
    public interface IAuthorizationRequirementData { }
}

namespace VK.Blocks.TestApp.Features
{
    using VK.Blocks.Authorization.Attributes;

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class AuthorizePermissionAttribute : Attribute, IAuthorizationRequirementData
    {
        public AuthorizePermissionAttribute(string permission) => Permission = permission;
        public string Permission { get; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class AuthorizeRolesAttribute : Attribute, IAuthorizationRequirementData
    {
        public AuthorizeRolesAttribute(params string[] roles) => Roles = roles;
        public string[] Roles { get; }
    }

    [AuthorizePermission("Users.Read")]
    public class UserController
    {
        [AuthorizePermission("Users.Write")]
        [AuthorizeRoles("Admin", "Manager")]
        public void UpdateUser() { }

        public void GetUser() { }
    }
}
""";

        var generator = new AuthorizationMetadataGenerator();

        // Act
        var driver = GeneratorTestHelper.RunGenerator(source, generator, assemblyName: "VK.Blocks.Authorization.UnitTests");

        // Assert
        var runResult = driver.GetRunResult();
        Assert.Single(runResult.GeneratedTrees);
        return Verify(driver);
    }
}






