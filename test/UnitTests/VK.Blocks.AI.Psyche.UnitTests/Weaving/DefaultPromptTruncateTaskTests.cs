using Microsoft.Extensions.Logging;
using Moq;
using VK.Blocks.AI.Psyche.Echo.Internal;
using VK.Blocks.AI.Psyche.UnitTests.Builders;

namespace VK.Blocks.AI.Psyche.UnitTests.Weaving;

/// <summary>
/// Unit tests for the <see cref="DefaultEchoTruncateTask"/> class.
/// Follows AP.01, CS.01, CS.03, and DL.01 rules.
/// </summary>
public sealed class DefaultPromptTruncateTaskTests : VKUnitTestBase
{
    [Fact]
    public async Task ExecuteAsync_WhenHistoryExceedsBudget_TruncatesOldestEchoes()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Message, MinRetainedTurns = 0 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder()
            .WithUserInput(string.Empty)
            .BuildContext();

        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 50,
            ReservedResponseTokens = 0
        };

        // 3 echoes of 30 tokens each. Budget is 50 tokens, so only the newest 1 fits.
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 1,
            Role = VKChatRole.User,
            Content = "Oldest Msg",
            TokenCount = 30
        });
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 2,
            Role = VKChatRole.Assistant,
            Content = "Middle Msg",
            TokenCount = 30
        });
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 3,
            Role = VKChatRole.User,
            Content = "Recent Msg",
            TokenCount = 30
        });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().ContainSingle();
        context.Echoes[0].Content.Should().Be("Recent Msg");
        context.State<VKPsycheEvictedState>()?.EvictedEchoes.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExecuteAsync_WhenUserEchoTracePresent_DeductsPrecalculatedUserTokensFromBudgetWithoutCallingTokenCounter()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Message, MinRetainedTurns = 0 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder()
            .WithUserInput("What is the weather today?")
            .BuildContext();

        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 60,
            ReservedResponseTokens = 0
        };

        // Attach pre-built UserEchoTrace with 20 tokens
        context.UserEchoTrace = new VKEchoTraceBuilder()
            .WithRole(VKChatRole.User)
            .WithContent(context.Request.UserInput)
            .WithTokenCount(20)
            .WithCreatedAt(context.CreatedAt)
            .Build();

        // Two history turns of 25 tokens each.
        // Budget = 60. NonHistory (UserInput) = 20. Remaining history budget = 40.
        // Turn 1 (25) + Turn 2 (25) = 50 > 40, so only newest 1 fits (Turn 2).
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 1,
            Role = VKChatRole.User,
            Content = "History Turn 1",
            TokenCount = 25
        });
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 2,
            Role = VKChatRole.Assistant,
            Content = "History Turn 2",
            TokenCount = 25
        });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().ContainSingle();
        context.Echoes[0].Content.Should().Be("History Turn 2");
        context.State<VKPsycheEvictedState>()?.EvictedEchoes.Should().HaveCount(1);

        // Verify that TokenCounter was NEVER called on this hot path!
        GetMock<IVKTokenCounter>().Verify(t => t.CountTokens(It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_WhenUserEchoTraceNull_FallsBackToTokenCounterForUserInput()
    {
        // Arrange
        GetMock<IVKTokenCounter>()
            .Setup(t => t.CountTokens("Stateless query", It.IsAny<string?>()))
            .Returns(20);

        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Message, MinRetainedTurns = 0 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder()
            .WithUserInput("Stateless query")
            .BuildContext();

        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 60,
            ReservedResponseTokens = 0
        };

        // UserEchoTrace is null (e.g. stateless request without session)
        context.UserEchoTrace = null;

        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 1,
            Role = VKChatRole.User,
            Content = "History Turn 1",
            TokenCount = 25
        });
        context.AddEcho(new VKEchoFragment
        {
            TurnIndex = 2,
            Role = VKChatRole.Assistant,
            Content = "History Turn 2",
            TokenCount = 25
        });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().ContainSingle();
        context.Echoes[0].Content.Should().Be("History Turn 2");

        // Verify TokenCounter was invoked on this cold fallback path
        GetMock<IVKTokenCounter>().Verify(t => t.CountTokens("Stateless query", It.IsAny<string?>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_WhenNoEchoes_ReturnsSuccess()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions(),
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Hello").BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 100,
            ReservedResponseTokens = 0
        };

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_WhenNonHistoryTokensExceedBudget_ReturnsContextBudgetExceeded()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions(),
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput("Input").BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 10,
            ReservedResponseTokens = 0
        };
        context.UserEchoTrace = new VKEchoTraceBuilder().WithTokenCount(30).Build();

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeFailure(VKWeavingErrors.ContextBudgetExceeded(30, 10));
    }

    [Fact]
    public async Task ExecuteAsync_TruncateByTurns_WhenHistoryExceedsBudget_RetainsLatestTurns()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Turn, MinRetainedTurns = 1 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput(string.Empty).BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 60,
            ReservedResponseTokens = 0
        };

        // Turn 1 (Oldest): User (15 tokens) + Assistant (15 tokens) = 30 tokens
        context.AddEcho(new VKEchoFragment { TurnIndex = 1, Role = VKChatRole.User, Content = "T1 User", TokenCount = 15 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 2, Role = VKChatRole.Assistant, Content = "T1 Assistant", TokenCount = 15 });

        // Turn 2 (Newest): User (20 tokens) + Assistant (20 tokens) = 40 tokens
        context.AddEcho(new VKEchoFragment { TurnIndex = 3, Role = VKChatRole.User, Content = "T2 User", TokenCount = 20 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 4, Role = VKChatRole.Assistant, Content = "T2 Assistant", TokenCount = 20 });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().HaveCount(2);
        context.Echoes[0].Content.Should().Be("T2 User");
        context.Echoes[1].Content.Should().Be("T2 Assistant");
        context.State<VKPsycheEvictedState>()?.EvictedEchoes.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExecuteAsync_TruncateByTurns_WhenMinRetainedTurnsExceedsBudget_ReturnsContextBudgetExceeded()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Turn, MinRetainedTurns = 1 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput(string.Empty).BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 30,
            ReservedResponseTokens = 0
        };

        // Turn 1 requires 50 tokens > 30 budget
        context.AddEcho(new VKEchoFragment { TurnIndex = 1, Role = VKChatRole.User, Content = "User Msg", TokenCount = 25 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 2, Role = VKChatRole.Assistant, Content = "Assistant Msg", TokenCount = 25 });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeFailure(VKWeavingErrors.ContextBudgetExceeded(50, 30));
    }

    [Fact]
    public async Task ExecuteAsync_TruncateByTurns_WhenMaxTurnsSpecified_LimitsRetainedTurns()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Turn, MaxTurns = 1, MinRetainedTurns = 0 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput(string.Empty).BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 200,
            ReservedResponseTokens = 0
        };

        // Turn 1
        context.AddEcho(new VKEchoFragment { TurnIndex = 1, Role = VKChatRole.User, Content = "T1 User", TokenCount = 10 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 2, Role = VKChatRole.Assistant, Content = "T1 Assistant", TokenCount = 10 });
        // Turn 2
        context.AddEcho(new VKEchoFragment { TurnIndex = 3, Role = VKChatRole.User, Content = "T2 User", TokenCount = 10 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 4, Role = VKChatRole.Assistant, Content = "T2 Assistant", TokenCount = 10 });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().HaveCount(2);
        context.Echoes[0].Content.Should().Be("T2 User");
        context.Echoes[1].Content.Should().Be("T2 Assistant");
        context.State<VKPsycheEvictedState>()?.EvictedEchoes.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExecuteAsync_TruncateByMessages_WhenMaxWindowSizeSpecified_EnforcesSlidingWindow()
    {
        // Arrange
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Message, MaxWindowSize = 2, MinRetainedTurns = 0 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput(string.Empty).BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 200,
            ReservedResponseTokens = 0
        };

        context.AddEcho(new VKEchoFragment { TurnIndex = 1, Role = VKChatRole.User, Content = "Msg 1", TokenCount = 10 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 2, Role = VKChatRole.Assistant, Content = "Msg 2", TokenCount = 10 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 3, Role = VKChatRole.User, Content = "Msg 3", TokenCount = 10 });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert
        result.Should().BeSuccess();
        context.Echoes.Should().HaveCount(2);
        context.Echoes[0].Content.Should().Be("Msg 2");
        context.Echoes[1].Content.Should().Be("Msg 3");
        context.State<VKPsycheEvictedState>()?.EvictedEchoes.Should().HaveCount(1);
    }

    [Fact]
    public async Task ExecuteAsync_WithMaxTokensCap_CapsHistoryBudget()
    {
        // Arrange: total budget 200, but MaxTokens caps history to 35 tokens
        var task = new DefaultEchoTruncateTask(
            GetMockObject<IVKTokenCounter>(),
            new VKEchoOptions { PruneUnit = VKEchoPruneUnit.Message, MaxTokens = 35, MinRetainedTurns = 0 },
            GetMockObject<ILogger<DefaultEchoTruncateTask>>());

        var (context, _) = new VKPsycheRequestBuilder().WithUserInput(string.Empty).BuildContext();
        context.TokenBudget = new VKPsycheTokenBudget
        {
            TotalLimit = 200,
            ReservedResponseTokens = 0
        };

        context.AddEcho(new VKEchoFragment { TurnIndex = 1, Role = VKChatRole.User, Content = "Msg 1", TokenCount = 20 });
        context.AddEcho(new VKEchoFragment { TurnIndex = 2, Role = VKChatRole.Assistant, Content = "Msg 2", TokenCount = 20 });

        // Act
        var result = await task.ExecuteAsync(context);

        // Assert: 20 + 20 = 40 > 35, so only newest 1 fits
        result.Should().BeSuccess();
        context.Echoes.Should().ContainSingle();
        context.Echoes[0].Content.Should().Be("Msg 2");
    }
}
