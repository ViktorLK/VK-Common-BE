using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.AI.Catalog.Internal;
using VK.Blocks.Testing;
using Xunit;

namespace VK.Blocks.AI.UnitTests.Catalog.Internal;

public sealed class InMemoryAIModelCatalogStoreTests : VKUnitTestBase
{
    private static InMemoryAIModelCatalogStore CreateSut() => new();

    private static VKAIModelMetadata CreateMetadata(string modelId, VKAIProviderType provider = VKAIProviderType.OpenAI) =>
        new()
        {
            Provider = provider,
            ModelId = modelId,
            ContextWindowSize = 128000,
            MaxOutputTokens = 16384
        };

    [Fact]
    public async Task GetAllAsync_WhenEmpty_ReturnsEmptySuccessResult()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.GetAllAsync(CancellationToken.None);

        // Assert
        result.Should().BeSuccess();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public void Seed_SingleNullMetadata_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Seed((VKAIModelMetadata)null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Seed_SingleMetadata_AddsModelAndReturnsFluentSelf()
    {
        // Arrange
        var sut = CreateSut();
        var model = CreateMetadata("gpt-6-astra");

        // Act
        var returned = sut.Seed(model);
        var result = await sut.GetAllAsync(CancellationToken.None);

        // Assert
        returned.Should().BeSameAs(sut);
        result.Should().BeSuccess();
        result.Value.Should().ContainSingle().Which.Should().Be(model);
    }

    [Fact]
    public void Seed_EnumerableNull_ThrowsArgumentNullException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Seed((IEnumerable<VKAIModelMetadata>)null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Seed_EnumerableWithNullElements_SkipsNullAndSeedsValidModels()
    {
        // Arrange
        var sut = CreateSut();
        var model1 = CreateMetadata("model-1");
        var model2 = CreateMetadata("model-2", VKAIProviderType.Anthropic);
        IEnumerable<VKAIModelMetadata> items = [model1, null!, model2];

        // Act
        var returned = sut.Seed(items);
        var result = await sut.GetAllAsync(CancellationToken.None);

        // Assert
        returned.Should().BeSameAs(sut);
        result.Should().BeSuccess();
        result.Value.Should().HaveCount(2);
        result.Value.Should().BeEquivalentTo(new[] { model1, model2 });
    }

    [Fact]
    public async Task Remove_ExistingAndNonExistentModels_UpdatesStoreAndReturnsFluentSelf()
    {
        // Arrange
        var sut = CreateSut();
        var model1 = CreateMetadata("model-1");
        var model2 = CreateMetadata("model-2");
        sut.Seed([model1, model2]);

        // Act
        var returned = sut.Remove("MODEL-1").Remove("   ").Remove("missing-model");
        var result = await sut.GetAllAsync(CancellationToken.None);

        // Assert
        returned.Should().BeSameAs(sut);
        result.Should().BeSuccess();
        result.Value.Should().ContainSingle().Which.Should().Be(model2);
    }

    [Fact]
    public async Task Clear_WhenPopulated_RemovesAllModelsAndReturnsFluentSelf()
    {
        // Arrange
        var sut = CreateSut();
        sut.Seed([CreateMetadata("model-1"), CreateMetadata("model-2")]);

        // Act
        var returned = sut.Clear();
        var result = await sut.GetAllAsync(CancellationToken.None);

        // Assert
        returned.Should().BeSameAs(sut);
        result.Should().BeSuccess();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAllAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        var act = () => sut.GetAllAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
