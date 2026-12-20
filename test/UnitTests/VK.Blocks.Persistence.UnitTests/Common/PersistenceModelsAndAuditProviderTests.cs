using VK.Blocks.Core;
using VK.Blocks.Persistence.Auditing.Internal;
using VK.Blocks.Persistence.EFCore.Interceptors.Internal;
using VK.Blocks.Testing;

namespace VK.Blocks.Persistence.UnitTests.Common;

public sealed class PersistenceModelsAndAuditProviderTests
{
    [Fact]
    public void NoOpAuditProvider_ShouldReturnNullUserAndTimeProviderUtcNow()
    {
        var fixedTime = new DateTimeOffset(2026, 8, 15, 9, 0, 0, TimeSpan.Zero);
        var fakeTime = new VKFakeTimeProvider(fixedTime);
        var provider = new NoOpAuditProvider(fakeTime);

        provider.CurrentUserId.Should().BeNull();
        provider.UtcNow.Should().Be(fixedTime);

        fakeTime.Advance(TimeSpan.FromMinutes(10));
        provider.UtcNow.Should().Be(fixedTime.AddMinutes(10));
    }

    [Fact]
    public void VKPersistenceOptionsAndQueryOptions_ShouldHaveSafeDefaults()
    {
        var options = new VKPersistenceOptions();
        options.Enabled.Should().BeTrue();
        options.EnableAuditing.Should().BeTrue();
        options.EnableSoftDelete.Should().BeTrue();
        options.DefaultCommandTimeoutSeconds.Should().Be(30);
        options.DefaultPageSize.Should().Be(20);
        options.MaxPageSize.Should().Be(200);
        options.DefaultTracking.Should().Be(VKQueryTracking.NoTracking);
        options.ConcurrencyRetryCount.Should().Be(3);

        var queryOptions = VKQueryOptions.Default;
        queryOptions.Tracking.Should().Be(VKQueryTracking.Default);
        queryOptions.Timeout.Should().BeNull();
        queryOptions.QueryTag.Should().BeNull();
        queryOptions.SplitQuery.Should().BeFalse();
        queryOptions.UseReadReplica.Should().BeFalse();
    }

    [Fact]
    public void VKOutboxMessage_ShouldPreserveAllProperties()
    {
        var id = Guid.NewGuid();
        var occurred = DateTimeOffset.UtcNow;
        var msg = new VKOutboxMessage
        {
            Id = id,
            EventType = "OrderCreated",
            Payload = "{\"id\":1}",
            OccurredOn = occurred,
            RetryCount = 2
        };

        msg.Id.Should().Be(id);
        msg.ProcessedOn.Should().BeNull();
        msg.RetryCount.Should().Be(2);
    }

    [Fact]
    public void VKPersistenceErrors_ShouldExposeStandardErrorCodes()
    {
        VKPersistenceErrors.UnitOfWork.SaveChangesFailed.Code.Should().Be("Persistence.UnitOfWork.SaveChangesFailed");
        VKPersistenceErrors.UnitOfWork.ConcurrentUpdate.Code.Should().Be("Persistence.UnitOfWork.ConcurrentUpdate");
        VKPersistenceErrors.Repository.EntityNotFound.Code.Should().Be("Persistence.Repository.EntityNotFound");
        VKPersistenceErrors.Repository.EntityAlreadyExists.Code.Should().Be("Persistence.Repository.EntityAlreadyExists");
        VKPersistenceErrors.Database.Timeout.Code.Should().Be("Persistence.Database.Timeout");
        VKPersistenceErrors.Database.Deadlock.Code.Should().Be("Persistence.Database.Deadlock");
        VKPersistenceErrors.Constraint.UniqueViolation.Code.Should().Be("Persistence.Constraint.UniqueViolation");
        VKPersistenceErrors.Constraint.ForeignKeyViolation.Code.Should().Be("Persistence.Constraint.ForeignKeyViolation");
        VKPersistenceErrors.Transaction.AlreadyActive.Code.Should().Be("Persistence.Transaction.AlreadyActive");
        VKPersistenceErrors.Transaction.NoActiveTransaction.Code.Should().Be("Persistence.Transaction.NoActiveTransaction");
        VKPersistenceErrors.Health.ConnectionUnhealthy.Code.Should().Be("Persistence.Health.ConnectionUnhealthy");
        VKPersistenceErrors.Health.MigrationPending.Code.Should().Be("Persistence.Health.MigrationPending");
    }

    [Fact]
    public void PhysicalDeleteRegistry_ShouldBeOneShotPerEntityInstance()
    {
        var entity = new object();

        PhysicalDeleteRegistry.ShouldPhysicalDelete(entity).Should().BeFalse();

        PhysicalDeleteRegistry.Register(entity);
        PhysicalDeleteRegistry.ShouldPhysicalDelete(entity).Should().BeTrue();
        // Consumed after first check
        PhysicalDeleteRegistry.ShouldPhysicalDelete(entity).Should().BeFalse();
    }
}
