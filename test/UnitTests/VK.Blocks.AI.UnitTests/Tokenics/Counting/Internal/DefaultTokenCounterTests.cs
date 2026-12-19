using System;
using FluentAssertions;
using VK.Blocks.AI.Tokenics.Counting.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Tokenics.Counting.Internal;

public sealed class DefaultTokenCounterTests : VKUnitTestBase
{
    private static DefaultTokenCounter CreateSut(VKCountingOptions? options = null) => new(options);

    [Fact]
    public void CountTokens_WhenTextIsNull_ReturnsZero()
    {
        var sut = CreateSut();

        int count = sut.CountTokens(null!);

        count.Should().Be(0);
    }

    [Fact]
    public void CountTokens_WhenTextIsEmpty_ReturnsZero()
    {
        var sut = CreateSut();

        int count = sut.CountTokens(string.Empty);

        count.Should().Be(0);
    }

    [Theory]
    [InlineData("Hello, world!", "gpt-4o", 4)]
    [InlineData("Hello, world!", "gpt-4-turbo", 4)]
    [InlineData("Hello, world!", "gpt-3.5-turbo", 4)]
    [InlineData("Hello, world!", "openai/gpt-4o-mini", 4)]
    [InlineData("Hello, world!", null, 4)]
    public void CountTokens_ForEnglishText_ReturnsExactTiktokenCount(string text, string? modelId, int expectedCount)
    {
        var sut = CreateSut();

        int count = sut.CountTokens(text, modelId);

        count.Should().Be(expectedCount);
    }

    [Fact]
    public void CountTokens_ForCjkText_UsesO200kForModernModelsAndCl100kForLegacyModels()
    {
        var sut = CreateSut();
        const string cjk = "こんにちは世界、これはテストです。";

        int o200kCount = sut.CountTokens(cjk, "gpt-4o");
        int cl100kCount = sut.CountTokens(cjk, "gpt-4-turbo");

        o200kCount.Should().BeGreaterThan(0);
        cl100kCount.Should().BeGreaterThan(o200kCount);
    }

    [Fact]
    public void CountTokens_MatchesEncodeTokenLength()
    {
        var sut = CreateSut();
        const string sample = "public sealed class VKTokenCounter { /* ADR-027 */ }";

        int count = sut.CountTokens(sample, "gpt-4o");
        var ids = sut.Encode(sample, "gpt-4o");

        ids.Should().HaveCount(count);
    }

    [Theory]
    [InlineData("gpt-4o")]
    [InlineData("gpt-3.5-turbo")]
    [InlineData("gemini-3.8-flash")]
    public void EncodeAndDecode_RoundTripsTextLosslessly(string modelId)
    {
        var sut = CreateSut();
        const string original = "VK.Blocks.AI industrial tokenizer — 你好世界 12345!";

        var tokenIds = sut.Encode(original, modelId);
        var decoded = sut.Decode(tokenIds, modelId);

        tokenIds.Should().NotBeEmpty();
        decoded.Should().Be(original);
    }

    [Fact]
    public void Encode_WhenTextIsNullOrEmpty_ReturnsEmpty()
    {
        var sut = CreateSut();

        sut.Encode(null!).Should().BeEmpty();
        sut.Encode(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Decode_WhenTokensNull_ThrowsArgumentNullException()
    {
        var sut = CreateSut();

        Action act = () => sut.Decode(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void CountTokens_WithEstimationMultiplier_AppliesToNonOpenAIModelsOnly()
    {
        var sut = CreateSut(new VKCountingOptions { Enabled = true, EstimationMultiplier = 1.25f });
        const string text = "The quick brown fox jumps over the lazy dog in Tokyo.";

        int exactOpenAI = sut.CountTokens(text, "gpt-4o");
        int baselineNonOpenAI = CreateSut().CountTokens(text, "gemini-3.8-flash");
        int multipliedNonOpenAI = sut.CountTokens(text, "gemini-3.8-flash");

        exactOpenAI.Should().Be(baselineNonOpenAI);
        multipliedNonOpenAI.Should().Be((int)Math.Ceiling(baselineNonOpenAI * 1.25f));
    }

    [Fact]
    public void ResolveTokenizer_CachesSharedEncodingInstancesAcrossCalls()
    {
        var (o200kA, exactA) = DefaultTokenCounter.ResolveTokenizer("gpt-4o");
        var (o200kB, exactB) = DefaultTokenCounter.ResolveTokenizer("gpt-6-sol");
        var (cl100kA, exactC) = DefaultTokenCounter.ResolveTokenizer("gpt-4-turbo");
        var (cl100kB, exactD) = DefaultTokenCounter.ResolveTokenizer("gpt-3.5-turbo");

        o200kA.Should().NotBeNull().And.BeSameAs(o200kB);
        cl100kA.Should().NotBeNull().And.BeSameAs(cl100kB);
        o200kA.Should().NotBeSameAs(cl100kA);
        exactA.Should().BeTrue();
        exactB.Should().BeTrue();
        exactC.Should().BeTrue();
        exactD.Should().BeTrue();
    }
}
