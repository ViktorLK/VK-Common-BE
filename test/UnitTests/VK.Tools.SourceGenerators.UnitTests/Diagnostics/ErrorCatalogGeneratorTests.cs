using VK.Tools.SourceGenerators;

namespace VK.Tools.SourceGenerators.UnitTests.Diagnostics;

public sealed class ErrorCatalogGeneratorTests
{
    [Fact]
    public Task Verify_ErrorCatalog_GeneratedCode()
    {
        // Arrange
        const string source = """
using VK.Blocks.Core.Results;

namespace VK.Blocks.Authentication.Errors
{
    public static class AuthenticationErrors
    {
        public static readonly VKError UserNotFound = new("Auth.UserNotFound", "The user was not found.");
        public static readonly VKError InvalidCredentials = VKError.Validation("Auth.InvalidCredentials", "Invalid username or password.");
    }
}

namespace VK.Blocks.Core.Results
{
    public enum VKErrorType
    {
        None = 0,
        Failure = 1,
        Validation = 2,
        NotFound = 3,
        Conflict = 4,
        Unauthorized = 5,
        Forbidden = 6
    }

    public sealed record VKError(string Code, string Description, VKErrorType Type = VKErrorType.Failure)
    {
        public static VKError Validation(string code, string description) => new(code, description, VKErrorType.Validation);
    }
}
""";

        var generator = new ErrorCatalogGenerator();

        // Act
        var driver = GeneratorTestHelper.RunGenerator(source, generator);

        // Assert
        var runResult = driver.GetRunResult();
        Assert.Single(runResult.GeneratedTrees);
        return Verify(driver);
    }
}





