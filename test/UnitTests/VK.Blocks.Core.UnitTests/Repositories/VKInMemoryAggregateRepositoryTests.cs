using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using VK.Blocks.Core.UnitTests.Domain;
using Xunit;

namespace VK.Blocks.Core.UnitTests.Repositories;

internal sealed class TestInMemoryAggregateRepository : VKInMemoryAggregateRepository<TestAggregateRoot, int>
{
    public TestInMemoryAggregateRepository() { }
    public TestInMemoryAggregateRepository(IEnumerable<TestAggregateRoot>? initial) : base(initial) { }
}

public sealed class VKInMemoryAggregateRepositoryTests
{
    [Fact]
    public async Task FindByIdAsync_WhenExists_ReturnsSuccess()
    {
        var repo = new TestInMemoryAggregateRepository();
        var item = new TestAggregateRoot(42);
        await repo.AddAsync(item);

        var result = await repo.FindByIdAsync(42);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(item);
    }

    [Fact]
    public async Task FindByIdAsync_WhenNotFound_ReturnsFailure()
    {
        var repo = new TestInMemoryAggregateRepository();

        var result = await repo.FindByIdAsync(999);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Repository.NotFound");
    }

    [Fact]
    public async Task ExistsAsync_WhenFoundAndNotFound_ReturnsCorrectBoolean()
    {
        var repo = new TestInMemoryAggregateRepository();
        await repo.AddAsync(new TestAggregateRoot(1));

        (await repo.ExistsAsync(1)).Should().BeTrue();
        (await repo.ExistsAsync(2)).Should().BeFalse();
    }

    [Fact]
    public async Task CountAsync_ReturnsCorrectCount()
    {
        var repo = new TestInMemoryAggregateRepository();
        (await repo.CountAsync()).Should().Be(0);

        await repo.AddAsync(new TestAggregateRoot(1));
        await repo.AddAsync(new TestAggregateRoot(2));

        (await repo.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task ListAllAsync_ReturnsAllStoredItems()
    {
        var repo = new TestInMemoryAggregateRepository([new(1), new(2), new(3)]);

        var result = await repo.ListAllAsync();

        result.IsSuccess.Should().BeTrue();
        result.Value!.Should().HaveCount(3);
    }

    [Fact]
    public async Task ListByIdsAsync_ReturnsMatchingItems()
    {
        var repo = new TestInMemoryAggregateRepository([new(1), new(2), new(3)]);

        var result = await repo.ListByIdsAsync([1, 3, 99]);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Select(x => x.Id).Should().BeEquivalentTo([1, 3]);
    }

    [Fact]
    public async Task ListPagedAsync_ReturnsPagedSubset()
    {
        var repo = new TestInMemoryAggregateRepository();
        for (int i = 1; i <= 25; i++)
        {
            await repo.AddAsync(new TestAggregateRoot(i));
        }

        var paged = await repo.ListPagedAsync(pageNumber: 2, pageSize: 10);

        paged.IsSuccess.Should().BeTrue();
        paged.Value!.PageNumber.Should().Be(2);
        paged.Value!.PageSize.Should().Be(10);
        paged.Value!.TotalCount.Should().Be(25);
        paged.Value!.Items.Should().HaveCount(10);
    }

    [Fact]
    public async Task StreamAsync_EnumeratesAllItems()
    {
        var repo = new TestInMemoryAggregateRepository([new(1), new(2), new(3)]);

        var items = new List<TestAggregateRoot>();
        await foreach (var item in repo.StreamAsync())
        {
            items.Add(item);
        }

        items.Should().HaveCount(3);
    }

    [Fact]
    public async Task AddAsync_WhenItemAlreadyExists_ReturnsFailure()
    {
        var repo = new TestInMemoryAggregateRepository();
        await repo.AddAsync(new TestAggregateRoot(1));

        var duplicateResult = await repo.AddAsync(new TestAggregateRoot(1));

        duplicateResult.IsFailure.Should().BeTrue();
        duplicateResult.FirstError.Code.Should().Be("Repository.AlreadyExists");
    }

    [Fact]
    public async Task UpdateAsync_WhenItemExists_Succeeds()
    {
        var repo = new TestInMemoryAggregateRepository();
        await repo.AddAsync(new TestAggregateRoot(1));

        var updateResult = await repo.UpdateAsync(new TestAggregateRoot(1));

        updateResult.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_WhenItemNotFound_ReturnsFailure()
    {
        var repo = new TestInMemoryAggregateRepository();

        var updateResult = await repo.UpdateAsync(new TestAggregateRoot(999));

        updateResult.IsFailure.Should().BeTrue();
        updateResult.FirstError.Code.Should().Be("Repository.NotFound");
    }

    [Fact]
    public async Task DeleteAsync_WhenFound_RemovesAndSucceeds()
    {
        var repo = new TestInMemoryAggregateRepository([new(1)]);

        var result = await repo.DeleteAsync(1);

        result.IsSuccess.Should().BeTrue();
        (await repo.ExistsAsync(1)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteAsync_WhenNotFound_ReturnsFailure()
    {
        var repo = new TestInMemoryAggregateRepository();

        var result = await repo.DeleteAsync(999);

        result.IsFailure.Should().BeTrue();
        result.FirstError.Code.Should().Be("Repository.NotFound");
    }

    [Fact]
    public async Task BatchOperations_AddRange_UpdateRange_DeleteRange_WorkCorrectly()
    {
        var repo = new TestInMemoryAggregateRepository();

        // AddRange
        var addResult = await repo.AddRangeAsync([new(1), new(2), new(3)]);
        addResult.IsSuccess.Should().BeTrue();
        (await repo.CountAsync()).Should().Be(3);

        // UpdateRange
        var updateResult = await repo.UpdateRangeAsync([new(1), new(2)]);
        updateResult.IsSuccess.Should().BeTrue();

        // DeleteRange
        var deleteResult = await repo.DeleteRangeAsync([1, 3]);
        deleteResult.IsSuccess.Should().BeTrue();
        (await repo.CountAsync()).Should().Be(1);
        (await repo.ExistsAsync(2)).Should().BeTrue();
    }

    [Fact]
    public async Task SeedAndClear_OperateCorrectly()
    {
        var repo = new TestInMemoryAggregateRepository();
        repo.Seed(new TestAggregateRoot(10))
            .Seed([new(20), new(30)]);

        (await repo.CountAsync()).Should().Be(3);

        repo.Clear()
            .Seed(new TestAggregateRoot(99));

        (await repo.CountAsync()).Should().Be(1);
        (await repo.ExistsAsync(99)).Should().BeTrue();
    }

    [Fact]
    public async Task Remove_OperatesCorrectly()
    {
        var repo = new TestInMemoryAggregateRepository();
        repo.Seed(new TestAggregateRoot(1))
            .Seed(new TestAggregateRoot(2));

        (await repo.CountAsync()).Should().Be(2);

        repo.Remove(1);

        (await repo.CountAsync()).Should().Be(1);
        (await repo.ExistsAsync(1)).Should().BeFalse();
        (await repo.ExistsAsync(2)).Should().BeTrue();
    }
}
