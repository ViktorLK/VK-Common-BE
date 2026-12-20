using VK.Blocks.Core;

namespace VK.Blocks.Identity.UnitTests.Tenant;

public sealed class VKTenantTests : VKUnitTestBase
{
    private readonly DateTimeOffset _now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithoutTrialEndsAt_StartsActiveWithFreePlanAndRaisesEvent()
    {
        var tenantId = new VKTenantId(Guid.NewGuid());
        var ownerId = new VKUserId(Guid.NewGuid());

        var result = VKTenant.Create(tenantId, "acme", ownerId, _now);

        result.Should().BeSuccess();
        var tenant = result.Value!;
        tenant.Status.Should().Be(VKTenantStatus.Active);
        tenant.Name.Should().Be("acme");
        tenant.DisplayName.Should().Be("acme");
        tenant.PlanType.Should().Be(VKTenantPlan.Free.Name);
        tenant.Plan.Name.Should().Be(VKTenantPlan.Free.Name);
        tenant.DomainEvents.Should().ContainSingle(e => e is VKTenantCreatedEvent);
    }

    [Fact]
    public void Create_WithTrialEndsAt_StartsInTrialStatus()
    {
        var tenant = VKTenant.Create(
            new VKTenantId(Guid.NewGuid()),
            "trial-co",
            new VKUserId(Guid.NewGuid()),
            _now,
            trialEndsAt: _now.AddDays(14)).Value!;

        tenant.Status.Should().Be(VKTenantStatus.Trial);
        tenant.TrialEndsAt.Should().Be(_now.AddDays(14));
    }

    [Fact]
    public void StateTransitions_TransferOwnerUpdateDetailsChangePlanSuspendActivateAndAddUser()
    {
        var owner1 = new VKUserId(Guid.NewGuid());
        var owner2 = new VKUserId(Guid.NewGuid());
        var member = new VKUserId(Guid.NewGuid());
        var tenant = VKTenant.Create(new VKTenantId(Guid.NewGuid()), "corp", owner1, _now).Value!;

        // Same owner transfer is idempotent (no new event)
        int countBefore = tenant.DomainEvents.Count;
        tenant.TransferOwnership(owner1, _now.AddMinutes(1)).Should().BeSuccess();
        tenant.DomainEvents.Should().HaveCount(countBefore);

        // New owner transfer
        tenant.TransferOwnership(owner2, _now.AddMinutes(2)).Should().BeSuccess();
        tenant.OwnerUserId.Should().Be(owner2);
        tenant.DomainEvents.Should().Contain(e => e is VKTenantOwnerTransferredEvent);

        // UpdateDetails & ChangePlan & UpdateSettings
        tenant.UpdateDetails("corp-new", "Corp Display", "Desc", "corp.example.com", "ext-org", _now.AddMinutes(3)).Should().BeSuccess();
        tenant.Name.Should().Be("corp-new");
        tenant.CustomDomain.Should().Be("corp.example.com");

        var proPlan = new VKTenantPlan("Pro", 50, 100, null);
        tenant.ChangePlan(proPlan, _now.AddMinutes(4)).Should().BeSuccess();
        tenant.PlanType.Should().Be("Pro");
        tenant.Quota.MaxMembers.Should().Be(50);

        tenant.UpdateSettings(VKTenantSettings.Default, _now.AddMinutes(5)).Should().BeSuccess();

        // Active tenant can add user, but cannot Activate again
        tenant.AddUser(member, _now.AddMinutes(6), VKTenantRole.Admin).Should().BeSuccess();
        tenant.Activate(_now.AddMinutes(6)).Should().BeFailure(VKTenantErrors.TenantAlreadyActive);

        // Suspend blocks AddUser, then Activate restores
        tenant.Suspend("Billing overdue", _now.AddMinutes(7)).Should().BeSuccess();
        tenant.Status.Should().Be(VKTenantStatus.Suspended);
        tenant.AddUser(member, _now.AddMinutes(8)).Should().BeFailure(VKTenantErrors.TenantSuspended);

        tenant.Activate(_now.AddMinutes(9)).Should().BeSuccess();
        tenant.Status.Should().Be(VKTenantStatus.Active);
    }

    [Fact]
    public void Archive_BlocksAllSubsequentMutationsAndDoubleArchive()
    {
        var tenant = VKTenant.Create(new VKTenantId(Guid.NewGuid()), "legacy", new VKUserId(Guid.NewGuid()), _now).Value!;

        tenant.Archive(_now.AddMinutes(1)).Should().BeSuccess();
        tenant.Status.Should().Be(VKTenantStatus.Archived);

        tenant.Archive(_now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantAlreadyArchived);
        tenant.TransferOwnership(new VKUserId(Guid.NewGuid()), _now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
        tenant.UpdateDetails("x", null, null, null, null, _now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
        tenant.ChangePlan(VKTenantPlan.Free, _now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
        tenant.UpdateSettings(VKTenantSettings.Default, _now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
        tenant.Suspend("reason", _now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
        tenant.Activate(_now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
        tenant.AddUser(new VKUserId(Guid.NewGuid()), _now.AddMinutes(2)).Should().BeFailure(VKTenantErrors.TenantArchived);
    }

    [Fact]
    public void Rehydrate_RestoresPersistedStateWithoutEvents()
    {
        var id = new VKTenantId(Guid.NewGuid());
        var owner = new VKUserId(Guid.NewGuid());

        var tenant = VKTenant.Rehydrate(
            id, "restored", "Restored", null, null, null,
            VKTenantStatus.Suspended, "Free", owner, null,
            VKTenantSettings.Default, VKTenantQuota.ForPlan(VKTenantPlan.Free), _now, null);

        tenant.Id.Should().Be(id);
        tenant.Status.Should().Be(VKTenantStatus.Suspended);
        tenant.UpdatedAt.Should().Be(_now);
        tenant.DomainEvents.Should().BeEmpty();
    }
}
