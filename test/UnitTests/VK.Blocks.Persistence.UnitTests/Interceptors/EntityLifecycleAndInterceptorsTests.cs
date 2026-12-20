using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Persistence.EFCore;
using VK.Blocks.Persistence.EFCore.Interceptors.Internal;

namespace VK.Blocks.Persistence.UnitTests.Interceptors;

public sealed class EntityLifecycleAndInterceptorsTests
{
    public sealed record TestDomainEvent(Guid EntityId) : IVKDomainEvent
    {
        public Guid EventId { get; } = Guid.NewGuid();
        public DateTimeOffset OccurredOn { get; } = DateTimeOffset.UtcNow;
    }

    public sealed class AuditableOrder : VKAggregateRoot<Guid>, IVKCreationAudited, IVKModificationAudited, IVKDeletionAudited, IVKSoftDeletable
    {
        public AuditableOrder() { }
        public AuditableOrder(Guid id, string title) : base(id) => Title = title;

        public string Title { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public VKUserId? CreatedBy { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public VKUserId? UpdatedBy { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public VKUserId? DeletedBy { get; set; }
        public bool IsDeleted { get; set; }

        public void MarkPlaced() => RaiseDomainEvent(new TestDomainEvent(Id));
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
    {
        public DbSet<AuditableOrder> Orders => Set<AuditableOrder>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<AuditableOrder>(b =>
            {
                b.HasKey(x => x.Id);
                b.Ignore(x => x.DomainEvents);
                b.Property(x => x.CreatedBy).HasConversion(v => v.HasValue ? v.Value.Value : (Guid?)null, v => v.HasValue ? new VKUserId(v.Value) : null);
                b.Property(x => x.UpdatedBy).HasConversion(v => v.HasValue ? v.Value.Value : (Guid?)null, v => v.HasValue ? new VKUserId(v.Value) : null);
                b.Property(x => x.DeletedBy).HasConversion(v => v.HasValue ? v.Value.Value : (Guid?)null, v => v.HasValue ? new VKUserId(v.Value) : null);
            });
        }
    }

    private sealed class StubAuditProvider(DateTimeOffset utcNow, VKUserId? userId) : IVKAuditProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
        public VKUserId? CurrentUserId { get; set; } = userId;
    }

    [Fact]
    public async Task AuditingAndSoftDeleteInterceptors_ShouldStampAuditFieldsAndSoftDelete()
    {
        var t1 = new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);
        var user1 = new VKUserId(Guid.NewGuid());
        var auditProvider = new StubAuditProvider(t1, user1);
        var processor = new DefaultEntityLifecycleProcessor(auditProvider);

        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase($"audit-softdelete-{Guid.NewGuid()}")
            .AddInterceptors(
                new VKAuditingInterceptor(processor, NullLogger<VKAuditingInterceptor>.Instance),
                new VKSoftDeleteInterceptor(processor, NullLogger<VKSoftDeleteInterceptor>.Instance))
            .Options;

        var orderId = Guid.NewGuid();
        await using var ctx = new TestDbContext(options);

        // 1. Create
        var order = new AuditableOrder(orderId, "Initial");
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        order.CreatedAt.Should().Be(t1);
        order.CreatedBy.Should().Be(user1);
        order.UpdatedAt.Should().BeNull();

        // 2. Modify (should update UpdatedAt/UpdatedBy and keep CreatedAt/CreatedBy immutable)
        var t2 = t1.AddHours(1);
        var user2 = new VKUserId(Guid.NewGuid());
        auditProvider.UtcNow = t2;
        auditProvider.CurrentUserId = user2;

        order.Title = "Updated";
        await ctx.SaveChangesAsync();

        order.UpdatedAt.Should().Be(t2);
        order.UpdatedBy.Should().Be(user2);
        order.CreatedAt.Should().Be(t1);
        order.CreatedBy.Should().Be(user1);

        // 3. Soft delete
        var t3 = t2.AddHours(1);
        var user3 = new VKUserId(Guid.NewGuid());
        auditProvider.UtcNow = t3;
        auditProvider.CurrentUserId = user3;

        ctx.Orders.Remove(order);
        await ctx.SaveChangesAsync();

        var persisted = await ctx.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId);
        persisted.Should().NotBeNull();
        persisted!.IsDeleted.Should().BeTrue();
        persisted.DeletedAt.Should().Be(t3);
        persisted.DeletedBy.Should().Be(user3);
        persisted.UpdatedAt.Should().Be(t3);
        persisted.UpdatedBy.Should().Be(user3);
    }

    [Fact]
    public async Task SoftDeleteInterceptor_WhenRegisteredForPhysicalDelete_ShouldPhysicallyRemoveRow()
    {
        var auditProvider = new StubAuditProvider(DateTimeOffset.UtcNow, new VKUserId(Guid.NewGuid()));
        var processor = new DefaultEntityLifecycleProcessor(auditProvider);

        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase($"physical-delete-{Guid.NewGuid()}")
            .AddInterceptors(new VKSoftDeleteInterceptor(processor, NullLogger<VKSoftDeleteInterceptor>.Instance))
            .Options;

        var orderId = Guid.NewGuid();
        await using var ctx = new TestDbContext(options);

        var order = new AuditableOrder(orderId, "ToPurge");
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        PhysicalDeleteRegistry.Register(order);
        ctx.Orders.Remove(order);
        await ctx.SaveChangesAsync();

        var persisted = await ctx.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == orderId);
        persisted.Should().BeNull();
    }

    [Fact]
    public async Task DomainEventsInterceptor_ShouldDispatchAndClearEventsAfterSaveChanges()
    {
        IReadOnlyCollection<IVKDomainEvent>? dispatched = null;
        var dispatcherMock = new Mock<IVKEventDispatcher>();
        dispatcherMock
            .Setup(d => d.DispatchAsync(It.IsAny<IEnumerable<IVKDomainEvent>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<IVKDomainEvent>, CancellationToken>((events, _) => dispatched = events.ToList())
            .Returns(ValueTask.CompletedTask);

        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase($"domain-events-{Guid.NewGuid()}")
            .AddInterceptors(new VKDomainEventsInterceptor(dispatcherMock.Object, NullLogger<VKDomainEventsInterceptor>.Instance))
            .Options;

        await using var ctx = new TestDbContext(options);

        var order = new AuditableOrder(Guid.NewGuid(), "WithEvents");
        order.MarkPlaced();
        ctx.Orders.Add(order);

        await ctx.SaveChangesAsync();

        order.DomainEvents.Should().BeEmpty();
        dispatched.Should().NotBeNull().And.HaveCount(1);
        dispatched!.First().Should().BeOfType<TestDomainEvent>().Which.EntityId.Should().Be(order.Id);
        dispatcherMock.Verify(
            d => d.DispatchAsync(It.IsAny<IEnumerable<IVKDomainEvent>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void BulkLifecycleHooks_ShouldSetAuditAndSoftDeleteProperties()
    {
        var now = new DateTimeOffset(2026, 9, 2, 14, 0, 0, TimeSpan.Zero);
        var user = new VKUserId(Guid.NewGuid());
        var processor = new DefaultEntityLifecycleProcessor(new StubAuditProvider(now, user));

        var updateSetter = new Mock<IVKPropertySetter<AuditableOrder>>();
        processor.ProcessBulkUpdate(updateSetter.Object);
        updateSetter.Verify(
            s => s.SetProperty(It.IsAny<System.Linq.Expressions.Expression<Func<AuditableOrder, DateTimeOffset?>>>(), now),
            Times.Once);
        updateSetter.Verify(
            s => s.SetProperty(It.IsAny<System.Linq.Expressions.Expression<Func<AuditableOrder, VKUserId?>>>(), user),
            Times.Once);

        var softDeleteSetter = new Mock<IVKPropertySetter<AuditableOrder>>();
        processor.ProcessBulkSoftDelete(softDeleteSetter.Object);
        softDeleteSetter.Verify(
            s => s.SetProperty(It.IsAny<System.Linq.Expressions.Expression<Func<AuditableOrder, bool>>>(), true),
            Times.Once);
        softDeleteSetter.Verify(
            s => s.SetProperty(It.IsAny<System.Linq.Expressions.Expression<Func<AuditableOrder, DateTimeOffset?>>>(), now),
            Times.Exactly(2));
        softDeleteSetter.Verify(
            s => s.SetProperty(It.IsAny<System.Linq.Expressions.Expression<Func<AuditableOrder, VKUserId?>>>(), user),
            Times.Exactly(2));
    }
}
