using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI.Prompting.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Prompting.Internal;

public sealed class BasicPromptTemplateEngineTests : VKUnitTestBase
{
    private static BasicPromptTemplateEngine CreateSut() => new();

    [Fact]
    public async Task RenderAsync_MatchingPlaceholders_ReplacesAllPlaceholders()
    {
        // Arrange
        var sut = CreateSut();
        const string templateText = "Hello {{Name}}, welcome to {{Place}}! Repeat: {{Name}}.";
        var variables = new Dictionary<string, object?>
        {
            ["Name"] = "Alice",
            ["Place"] = "Wonderland"
        };

        // Act
        var result = await sut.RenderAsync(templateText, variables);

        // Assert
        result.Should().BeSuccessWithValue("Hello Alice, welcome to Wonderland! Repeat: Alice.");
    }

    [Fact]
    public async Task RenderAsync_NullVariableValue_SkipsPlaceholder()
    {
        // Arrange
        var sut = CreateSut();
        const string templateText = "Hello {{Name}}, your role is {{Role}}.";
        var variables = new Dictionary<string, object?>
        {
            ["Name"] = "Bob",
            ["Role"] = null
        };

        // Act
        var result = await sut.RenderAsync(templateText, variables);

        // Assert
        result.Should().BeSuccessWithValue("Hello Bob, your role is {{Role}}.");
    }

    [Fact]
    public async Task RenderAsync_NullVariables_ReturnsOriginalTemplateText()
    {
        // Arrange
        var sut = CreateSut();
        const string templateText = "Hello {{Name}}.";

        // Act
        var result = await sut.RenderAsync(templateText, variables: null);

        // Assert
        result.Should().BeSuccessWithValue(templateText);
    }

    [Fact]
    public async Task RenderAsync_EmptyVariables_ReturnsOriginalTemplateText()
    {
        // Arrange
        var sut = CreateSut();
        const string templateText = "Hello {{Name}}.";
        var variables = new Dictionary<string, object?>();

        // Act
        var result = await sut.RenderAsync(templateText, variables);

        // Assert
        result.Should().BeSuccessWithValue(templateText);
    }

    [Fact]
    public async Task RenderAsync_TextWithoutPlaceholders_ReturnsOriginalTemplateText()
    {
        // Arrange
        var sut = CreateSut();
        const string templateText = "Plain prompt text without markers.";
        var variables = new Dictionary<string, object?>
        {
            ["Name"] = "Alice"
        };

        // Act
        var result = await sut.RenderAsync(templateText, variables);

        // Assert
        result.Should().BeSuccessWithValue(templateText);
    }

    [Fact]
    public async Task RenderAsync_NullTemplateText_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = async () => await sut.RenderAsync(null!);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }
}
