using System;
using System.Collections.Generic;
using System.Linq;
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

namespace VK.Blocks.AI.Psyche.IntegrationTests.Weaving;

/// <summary>
/// Deep integration tests verifying Prompt Generation & Weaving:
/// topological sorting of 4 relative depth anchors and timeline anchors,
/// DoS defense against oversized template variables, HTML/XML tag sanitization,
/// and prompt integrity under constrained budgets.
/// Follows AP.01 (sealed class default), CS.01, CS.03, and DL.01.
/// </summary>
public sealed class PsychePromptGenerationTests : PsycheIntegrationTestBase
{
    [Fact]
    public async Task WeaveAsync_AllRelativeDepthAnchors_TopologicallyPositionsSegmentsAroundPillars()
    {
        // [DL.01] Happy Path: Verifies topological order across BeforeDirective, AfterDirective, BeforePersona, AfterPersona
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var directiveId = VKDirectiveId.New(GuidGenerator);
        var personaId = VKPersonaId.New(GuidGenerator);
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

            db.Directives.Add(new VKPsycheDirectiveEntity
            {
                TenantId = tenantId,
                Id = directiveId,
                Overview = "--- CORE DIRECTIVE BODY ---",
                Priority = 1,
                CreatedAt = now
            });

            db.Personas.Add(new VKPsychePersonaEntity
            {
                TenantId = tenantId,
                Id = personaId,
                Name = "CorePersona",
                Description = "--- CORE PERSONA BODY ---",
                Priority = 1,
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        using var customProvider = CreateCustomServiceProvider(services =>
        {
            services.AddScoped<IVKPsychePipelineStage>(_ => new CustomAnchorsTestStage(context =>
            {
                context.AddSegment(new VKPromptSegment
                {
                    Payload = new VKPromptPayload { Content = "--- ANCHOR: BEFORE DIRECTIVE ---" },
                    Coordinates = new VKPromptCoordinates { RelativeDepth = VKPromptRelativeDepth.BeforeDirective, DepthPriority = 10 }
                });

                context.AddSegment(new VKPromptSegment
                {
                    Payload = new VKPromptPayload { Content = "--- ANCHOR: AFTER DIRECTIVE ---" },
                    Coordinates = new VKPromptCoordinates { RelativeDepth = VKPromptRelativeDepth.AfterDirective, DepthPriority = 10 }
                });

                context.AddSegment(new VKPromptSegment
                {
                    Payload = new VKPromptPayload { Content = "--- ANCHOR: BEFORE PERSONA ---" },
                    Coordinates = new VKPromptCoordinates { RelativeDepth = VKPromptRelativeDepth.BeforePersona, DepthPriority = 10 }
                });

                context.AddSegment(new VKPromptSegment
                {
                    Payload = new VKPromptPayload { Content = "--- ANCHOR: AFTER PERSONA ---" },
                    Coordinates = new VKPromptCoordinates { RelativeDepth = VKPromptRelativeDepth.AfterPersona, DepthPriority = 10 }
                });
            }));
        });

        using var scope = customProvider.CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Topological layout test",
            SessionId = sessionId,
            DirectiveIds = [directiveId],
            PersonaId = personaId,
            WeaveOnly = true
        };

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var sysContent = string.Join("\n", result.Value!.Messages.Where(m => m.Role == VKChatRole.System).Select(m => m.Content));

        var beforeDirectiveIdx = sysContent.IndexOf("--- ANCHOR: BEFORE DIRECTIVE ---", StringComparison.Ordinal);
        var directiveIdx = sysContent.IndexOf("--- CORE DIRECTIVE BODY ---", StringComparison.Ordinal);
        var afterDirectiveIdx = sysContent.IndexOf("--- ANCHOR: AFTER DIRECTIVE ---", StringComparison.Ordinal);
        var beforePersonaIdx = sysContent.IndexOf("--- ANCHOR: BEFORE PERSONA ---", StringComparison.Ordinal);
        var personaIdx = sysContent.IndexOf("--- CORE PERSONA BODY ---", StringComparison.Ordinal);
        var afterPersonaIdx = sysContent.IndexOf("--- ANCHOR: AFTER PERSONA ---", StringComparison.Ordinal);

        beforeDirectiveIdx.Should().BeGreaterThanOrEqualTo(0);
        directiveIdx.Should().BeGreaterThan(beforeDirectiveIdx);
        afterDirectiveIdx.Should().BeGreaterThan(directiveIdx);
        beforePersonaIdx.Should().BeGreaterThan(afterDirectiveIdx);
        personaIdx.Should().BeGreaterThan(beforePersonaIdx);
        afterPersonaIdx.Should().BeGreaterThan(personaIdx);
    }

    [Fact]
    public async Task WeaveAsync_TemplateVariablesExceedingMaxLength_FailsWithReplacementTooLong()
    {
        // [DL.01] Boundary / Security: Replacements exceeding MaxReplacementLength fail fast to prevent DoS
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var directiveId = VKDirectiveId.New(GuidGenerator);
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

            db.Directives.Add(new VKPsycheDirectiveEntity
            {
                TenantId = tenantId,
                Id = directiveId,
                Overview = "Welcome {{unbounded_variable}} to cluster.",
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        // Default MaxReplacementLength is 32,768. We pass 35,000 chars
        var request = new VKPsycheRequest
        {
            UserInput = "Process variable expansion",
            SessionId = sessionId,
            DirectiveIds = [directiveId],
            WeaveOnly = true
        }.WithArgs(new VKWeavingArgs
        {
            Replacements = new Dictionary<string, object?>
            {
                ["unbounded_variable"] = new string('Z', 35_000)
            }
        });

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert: DoS protection triggers with ReplacementTooLong error
        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("AI.Weaving.ReplacementTooLong");
    }

    [Fact]
    public async Task WeaveAsync_SanitizeVariables_EscapesXmlAndHtmlInReplacements()
    {
        // [DL.01] Security: When SanitizeVariables is true, HTML/XML tags in replacement variables are escaped
        // Arrange
        var tenantId = VKTenantId.New(GuidGenerator);
        TenantProvider.CurrentTenantId = tenantId;
        var sessionId = VKSessionId.New(GuidGenerator);
        var directiveId = VKDirectiveId.New(GuidGenerator);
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

            db.Directives.Add(new VKPsycheDirectiveEntity
            {
                TenantId = tenantId,
                Id = directiveId,
                Overview = "User Note: {{user_note}}",
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }

        using var scope = CreateScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IVKPsychePipeline>();

        var request = new VKPsycheRequest
        {
            UserInput = "Perform safe injection check",
            SessionId = sessionId,
            DirectiveIds = [directiveId],
            WeaveOnly = true
        }.WithArgs(new VKWeavingArgs
        {
            SanitizeVariables = true,
            Replacements = new Dictionary<string, object?>
            {
                ["user_note"] = "<script>alert('xss')</script>"
            }
        });

        // Act
        var result = await pipeline.ExecuteAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var content = string.Join("\n", result.Value!.Messages.Where(m => m.Role == VKChatRole.System).Select(m => m.Content));

        // Raw unescaped <script> tag must NOT be present
        content.Should().NotContain("<script>alert('xss')</script>");
        // Escaped representation must be present
        content.Should().Contain("&lt;script&gt;alert('xss')&lt;/script&gt;");
    }

    private sealed class CustomAnchorsTestStage : IVKPsychePipelineStage
    {
        private readonly Action<VKPsycheContext> _injector;

        public CustomAnchorsTestStage(Action<VKPsycheContext> injector)
        {
            _injector = VKGuard.NotNull(injector);
        }

        public VKPipelineSchedule Schedule => new(995, false, null, VKPipelinePhase.Before);

        public Task<VKResult> ExecuteAsync(VKPsycheContext context, CancellationToken cancellationToken = default)
        {
            _injector(context);
            return Task.FromResult(VKResult.Success());
        }
    }
}
