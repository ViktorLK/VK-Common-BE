using FluentAssertions;
using VK.Blocks.Authorization;
using VK.Blocks.Authorization.Common.Diagnostics.Internal;
using VK.Blocks.Core;

namespace VK.Blocks.Authorization.UnitTests.Diagnostics.Internal;

public sealed class AuthorizationDiagnosticsTests
{
    [Fact]
    public void RecordDecision_ShouldNotThrow()
    {
        // Act
        var act = () => AuthorizationDiagnostics.RecordDecision("TestPolicy", true);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void RecordFailure_ShouldNotThrow()
    {
        // Act
        var error = new VKError("CODE", "Message", VKErrorType.Failure);
        var act = () => AuthorizationDiagnostics.RecordFailure("TestPolicy", error);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void RecordEvaluationDuration_ShouldNotThrow()
    {
        // Act
        var act = () => AuthorizationDiagnostics.RecordEvaluationDuration("TestPolicy", 123.45, true);

        // Assert
        act.Should().NotThrow();
    }
}
