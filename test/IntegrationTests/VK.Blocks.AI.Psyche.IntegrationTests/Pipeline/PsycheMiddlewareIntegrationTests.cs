using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using VK.Blocks.AI;
using VK.Blocks.AI.Psyche;
using VK.Blocks.AI.Psyche.EFCore;
using VK.Blocks.AI.Psyche.IntegrationTests.Fixtures;
using VK.Blocks.Core;
using Xunit;

namespace VK.Blocks.AI.Psyche.IntegrationTests.Pipeline;

/// <summary>
/// Integration tests verifying the Onion Middleware execution chain in Psyche:
/// pre/post execution interception around the terminal ChatEngine call,
/// and fast-fail short-circuiting preventing downstream LLM invocation.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsycheMiddlewareIntegrationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task ExecuteAsync_CustomOnionMiddleware_ExecutesInOrderAroundChatEngine()
    {
        // [DL.01] Happy Path: Custom middleware executes Pre-LLM logic, invokes next, and executes Post-LLM logic
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = sessionId,
                Status = VKSessionStatus.Active,
                CreatedAt = now
            });
            await db.SaveChangesAsync();
        }

        var executionTrace = new List<string>();
        var testMiddleware = new RecordingTestMiddleware(executionTrace);

        using var customProvider = CreateCustomServiceProvider(services =>
        {
            services.AddSingleton<IVKPsycheMiddleware>(testMiddleware);
        });

        using var scope = customProvider.CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Normal architectural question",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        executionTrace.Should().ContainInOrder("Middleware:Before", "Middleware:After");
    }

    [Fact]
    public async Task ExecuteAsync_MiddlewareAbort_ShortCircuitsPipelineWithoutInvokingChatEngine()
    {
        // [DL.01] Permission / Guard Boundary: Middleware detects prohibited input and short-circuits with failure
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var now = DateTimeOffset.UtcNow;

        await using (var db = CreateDbContext())
        {
            db.Sessions.Add(new VKPsycheSessionEntity
            {
                TenantId = tenantId,
                Id = sessionId,
                Status = VKSessionStatus.Active,
                CreatedAt = now
            });
            await db.SaveChangesAsync();
        }

        ChatEngine.ClearBatches();
        var securityError = VKError.Forbidden("AI.Security.ProhibitedContent", "Input was blocked by security audit middleware.");
        var blockingMiddleware = new SecurityGuardMiddleware("INJECTION_ATTEMPT", securityError);

        using var customProvider = CreateCustomServiceProvider(services =>
        {
            services.AddSingleton<IVKPsycheMiddleware>(blockingMiddleware);
        });

        using var scope = customProvider.CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Malicious payload: INJECTION_ATTEMPT drop database",
            SessionId = sessionId,
            WeaveOnly = false
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(securityError);

        // Terminal ChatEngine MUST NOT have been invoked
        ChatEngine.ReceivedMessageBatches.Should().BeEmpty();
    }

    private sealed class RecordingTestMiddleware : IVKPsycheMiddleware
    {
        private readonly List<string> _trace;

        public RecordingTestMiddleware(List<string> trace)
        {
            _trace = VKGuard.NotNull(trace);
        }

        public async Task<VKResult> InvokeAsync(VKPsycheContext context, VKPipelineDelegate next, CancellationToken cancellationToken = default)
        {
            _trace.Add("Middleware:Before");
            var result = await next();
            _trace.Add("Middleware:After");
            return result;
        }
    }

    private sealed class SecurityGuardMiddleware : IVKPsycheMiddleware
    {
        private readonly string _keyword;
        private readonly VKError _error;

        public SecurityGuardMiddleware(string keyword, VKError error)
        {
            _keyword = VKGuard.NotNullOrWhiteSpace(keyword);
            _error = VKGuard.NotNull(error);
        }

        public async Task<VKResult> InvokeAsync(VKPsycheContext context, VKPipelineDelegate next, CancellationToken cancellationToken = default)
        {
            if (context.Request.UserInput.Contains(_keyword, StringComparison.OrdinalIgnoreCase))
            {
                return VKResult.Failure(_error);
            }

            return await next();
        }
    }
}
