using System;
using VK.Blocks.AI;
using VK.Blocks.AI.Synapse;
using VK.Blocks.AI.Synapse.Resilience.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Resilience;

public sealed class DefaultAIFailurePolicyTests
{
    private readonly DefaultAIFailurePolicy _sut = new();

    [Theory]
    [InlineData(VKAIFailureKind.Transport, VKAIFailureAction.Switch)]
    [InlineData(VKAIFailureKind.ServerError, VKAIFailureAction.Switch)]
    [InlineData(VKAIFailureKind.RateLimited, VKAIFailureAction.Switch)]
    [InlineData(VKAIFailureKind.AuthFailed, VKAIFailureAction.DisableConnection)]
    [InlineData(VKAIFailureKind.BadRequest, VKAIFailureAction.Stop)]
    [InlineData(VKAIFailureKind.ContentRejected, VKAIFailureAction.Stop)]
    [InlineData(VKAIFailureKind.Cancelled, VKAIFailureAction.Stop)]
    [InlineData(VKAIFailureKind.Timeout, VKAIFailureAction.Stop)]
    [InlineData(VKAIFailureKind.StreamInterrupted, VKAIFailureAction.Stop)]
    [InlineData((VKAIFailureKind)255, VKAIFailureAction.Stop)]
    public void Evaluate_MapsFailureKindToExpectedAction(VKAIFailureKind kind, VKAIFailureAction expected)
    {
        _sut.Evaluate(kind).Should().Be(expected);
    }

    [Fact]
    public void EvaluateOutcome_WhenNull_ThrowsArgumentNullException()
    {
        Action act = () => _sut.EvaluateOutcome(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void EvaluateOutcome_WhenSuccess_RecordsSuccessAndDoesNotSwitch()
    {
        var outcome = CreateOutcome(isSuccess: true);
        var directive = _sut.EvaluateOutcome(outcome);

        directive.Should().Be(new VKAIFailureDirective(
            VKAIFailureAction.Stop,
            VKAIHealthAction.RecordSuccess,
            IsSwitchable: false,
            UnpinAffinity: false));
    }

    [Fact]
    public void EvaluateOutcome_WhenCancelled_StopsWithNoHealthChange()
    {
        var outcome = CreateOutcome(isSuccess: false, failureKind: VKAIFailureKind.Cancelled);
        var directive = _sut.EvaluateOutcome(outcome);

        directive.Should().Be(new VKAIFailureDirective(
            VKAIFailureAction.Stop,
            VKAIHealthAction.None,
            IsSwitchable: false,
            UnpinAffinity: false));
    }

    [Theory]
    [InlineData(429, VKAIFailureKind.None, false, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Switch, true, true)]
    [InlineData(null, VKAIFailureKind.RateLimited, true, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Stop, false, false)]
    [InlineData(429, VKAIFailureKind.RateLimited, false, true, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Stop, false, true)]
    [InlineData(429, VKAIFailureKind.RateLimited, false, false, VKAIFailureDisposition.TerminalRejected, VKAIFailureAction.Stop, false, true)]
    public void EvaluateOutcome_RateLimited_ComputesExpectedDirective(
        int? statusCode,
        VKAIFailureKind kind,
        bool firstChunkCommitted,
        bool hasToolSideEffects,
        VKAIFailureDisposition disposition,
        VKAIFailureAction expectedAction,
        bool expectedSwitchable,
        bool expectedUnpin)
    {
        var outcome = CreateOutcome(
            isSuccess: false,
            failureKind: kind,
            httpStatusCode: statusCode,
            firstChunkCommitted: firstChunkCommitted,
            hasToolSideEffects: hasToolSideEffects,
            disposition: disposition);

        var directive = _sut.EvaluateOutcome(outcome);

        directive.RoutingAction.Should().Be(expectedAction);
        directive.HealthAction.Should().Be(VKAIHealthAction.RecordCooldown);
        directive.IsSwitchable.Should().Be(expectedSwitchable);
        directive.UnpinAffinity.Should().Be(expectedUnpin);
    }

    [Theory]
    [InlineData(401, VKAIFailureKind.None, false, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.DisableConnection, true, true)]
    [InlineData(403, VKAIFailureKind.AuthFailed, false, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.DisableConnection, true, true)]
    [InlineData(401, VKAIFailureKind.AuthFailed, true, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Stop, false, false)]
    [InlineData(401, VKAIFailureKind.AuthFailed, false, true, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Stop, false, true)]
    [InlineData(401, VKAIFailureKind.AuthFailed, false, false, VKAIFailureDisposition.TerminalRejected, VKAIFailureAction.Stop, false, true)]
    public void EvaluateOutcome_AuthFailed_IsolatesAndComputesSwitchability(
        int? statusCode,
        VKAIFailureKind kind,
        bool firstChunkCommitted,
        bool hasToolSideEffects,
        VKAIFailureDisposition disposition,
        VKAIFailureAction expectedAction,
        bool expectedSwitchable,
        bool expectedUnpin)
    {
        var outcome = CreateOutcome(
            isSuccess: false,
            failureKind: kind,
            httpStatusCode: statusCode,
            firstChunkCommitted: firstChunkCommitted,
            hasToolSideEffects: hasToolSideEffects,
            disposition: disposition);

        var directive = _sut.EvaluateOutcome(outcome);

        directive.RoutingAction.Should().Be(expectedAction);
        directive.HealthAction.Should().Be(VKAIHealthAction.Isolate);
        directive.IsSwitchable.Should().Be(expectedSwitchable);
        directive.UnpinAffinity.Should().Be(expectedUnpin);
    }

    [Theory]
    [InlineData(400, VKAIFailureKind.None)]
    [InlineData(null, VKAIFailureKind.BadRequest)]
    [InlineData(null, VKAIFailureKind.ContentRejected)]
    public void EvaluateOutcome_BadRequestOrContentRejected_StopsWithoutHealthChange(int? statusCode, VKAIFailureKind kind)
    {
        var outcome = CreateOutcome(isSuccess: false, failureKind: kind, httpStatusCode: statusCode);
        var directive = _sut.EvaluateOutcome(outcome);

        directive.Should().Be(new VKAIFailureDirective(
            VKAIFailureAction.Stop,
            VKAIHealthAction.None,
            IsSwitchable: false,
            UnpinAffinity: false));
    }

    [Theory]
    [InlineData(500, VKAIFailureKind.None, false, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Switch, true, true)]
    [InlineData(503, VKAIFailureKind.ServerError, false, false, VKAIFailureDisposition.OutcomeUnknown, VKAIFailureAction.Stop, false, true)]
    [InlineData(null, VKAIFailureKind.Transport, true, false, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Stop, false, false)]
    [InlineData(null, VKAIFailureKind.Transport, false, true, VKAIFailureDisposition.RequestNotAccepted, VKAIFailureAction.Stop, false, true)]
    [InlineData(502, VKAIFailureKind.ServerError, false, false, VKAIFailureDisposition.TerminalRejected, VKAIFailureAction.Stop, false, true)]
    public void EvaluateOutcome_ServerErrorOrTransport_RecordsFailureAndEvaluatesStopConditions(
        int? statusCode,
        VKAIFailureKind kind,
        bool firstChunkCommitted,
        bool hasToolSideEffects,
        VKAIFailureDisposition disposition,
        VKAIFailureAction expectedAction,
        bool expectedSwitchable,
        bool expectedUnpin)
    {
        var outcome = CreateOutcome(
            isSuccess: false,
            failureKind: kind,
            httpStatusCode: statusCode,
            firstChunkCommitted: firstChunkCommitted,
            hasToolSideEffects: hasToolSideEffects,
            disposition: disposition);

        var directive = _sut.EvaluateOutcome(outcome);

        directive.RoutingAction.Should().Be(expectedAction);
        directive.HealthAction.Should().Be(VKAIHealthAction.RecordFailure);
        directive.IsSwitchable.Should().Be(expectedSwitchable);
        directive.UnpinAffinity.Should().Be(expectedUnpin);
    }

    [Theory]
    [InlineData(408, VKAIFailureKind.None, false, true)]
    [InlineData(null, VKAIFailureKind.Timeout, false, true)]
    [InlineData(null, VKAIFailureKind.StreamInterrupted, true, false)]
    public void EvaluateOutcome_TimeoutOrStreamInterrupted_StopsAndRecordsFailure(
        int? statusCode,
        VKAIFailureKind kind,
        bool firstChunkCommitted,
        bool expectedUnpin)
    {
        var outcome = CreateOutcome(
            isSuccess: false,
            failureKind: kind,
            httpStatusCode: statusCode,
            firstChunkCommitted: firstChunkCommitted);

        var directive = _sut.EvaluateOutcome(outcome);

        directive.Should().Be(new VKAIFailureDirective(
            VKAIFailureAction.Stop,
            VKAIHealthAction.RecordFailure,
            IsSwitchable: false,
            UnpinAffinity: expectedUnpin));
    }

    [Theory]
    [InlineData(404)]
    [InlineData(422)]
    [InlineData(null)]
    public void EvaluateOutcome_Other4xxOrUnknown_StopsWithNoHealthChange(int? statusCode)
    {
        var outcome = CreateOutcome(isSuccess: false, failureKind: VKAIFailureKind.None, httpStatusCode: statusCode);
        var directive = _sut.EvaluateOutcome(outcome);

        directive.Should().Be(new VKAIFailureDirective(
            VKAIFailureAction.Stop,
            VKAIHealthAction.None,
            IsSwitchable: false,
            UnpinAffinity: false));
    }

    [Fact]
    public void InterfaceDefaultEvaluateOutcome_CoversSuccessAndFailureBranches()
    {
        IVKAIFailurePolicy policy = new MinimalFailurePolicy();

        var success = policy.EvaluateOutcome(CreateOutcome(isSuccess: true));
        success.HealthAction.Should().Be(VKAIHealthAction.RecordSuccess);
        success.IsSwitchable.Should().BeFalse();

        var authFail = policy.EvaluateOutcome(CreateOutcome(isSuccess: false, failureKind: VKAIFailureKind.AuthFailed));
        authFail.HealthAction.Should().Be(VKAIHealthAction.Isolate);
        authFail.IsSwitchable.Should().BeTrue();

        var rateLimited = policy.EvaluateOutcome(CreateOutcome(isSuccess: false, failureKind: VKAIFailureKind.RateLimited));
        rateLimited.HealthAction.Should().Be(VKAIHealthAction.RecordCooldown);
        rateLimited.IsSwitchable.Should().BeTrue();

        var serverError = policy.EvaluateOutcome(CreateOutcome(isSuccess: false, failureKind: VKAIFailureKind.ServerError));
        serverError.HealthAction.Should().Be(VKAIHealthAction.RecordFailure);
        serverError.IsSwitchable.Should().BeTrue();

        var badRequest = policy.EvaluateOutcome(CreateOutcome(isSuccess: false, failureKind: VKAIFailureKind.BadRequest));
        badRequest.HealthAction.Should().Be(VKAIHealthAction.None);
        badRequest.IsSwitchable.Should().BeFalse();
        badRequest.UnpinAffinity.Should().BeFalse();
    }

    private sealed class MinimalFailurePolicy : IVKAIFailurePolicy
    {
        public VKAIFailureAction Evaluate(VKAIFailureKind failureKind) => failureKind switch
        {
            VKAIFailureKind.AuthFailed => VKAIFailureAction.DisableConnection,
            VKAIFailureKind.RateLimited or VKAIFailureKind.ServerError => VKAIFailureAction.Switch,
            _ => VKAIFailureAction.Stop
        };
    }

    private static VKAIInvocationOutcome CreateOutcome(
        bool isSuccess,
        VKAIFailureKind failureKind = VKAIFailureKind.None,
        int? httpStatusCode = null,
        bool firstChunkCommitted = false,
        bool hasToolSideEffects = false,
        VKAIFailureDisposition disposition = VKAIFailureDisposition.RequestNotAccepted)
    {
        return new VKAIInvocationOutcome
        {
            InvocationId = "inv-1",
            ConnectionId = "conn-1",
            IsSuccess = isSuccess,
            FailureKind = failureKind,
            HttpStatusCode = httpStatusCode,
            FirstChunkCommitted = firstChunkCommitted,
            HasToolSideEffects = hasToolSideEffects,
            FailureDisposition = disposition
        };
    }
}
