using VK.Blocks.Core;

namespace VK.Blocks.Identity.UnitTests.TenantUser;

public sealed class VKTenantUserTests : VKUnitTestBase
{
    private readonly DateTimeOffset _now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WhenDefaultTenantId_FailsWithInvalidTenantId()
    {
        var result = VKTenantUser.Create(VKTenantId.Default, new VKUserId(Guid.NewGuid()), _now);

        result.Should().BeFailure(VKTenantUserErrors.InvalidTenantId);
    }

    [Fact]
    public void Create_WhenAnonymousUserId_FailsWithInvalidUserId()
    {
        var result = VKTenantUser.Create(new VKTenantId(Guid.NewGuid()), VKUserId.Anonymous, _now);

        result.Should().BeFailure(VKTenantUserErrors.InvalidUserId);
    }

    [Fact]
    public void CreateAndBehaviors_UpdateRoleProfileSuspendActivateAndRaiseEvents()
    {
        var tenantId = new VKTenantId(Guid.NewGuid());
        var userId = new VKUserId(Guid.NewGuid());
        var inviterId = new VKUserId(Guid.NewGuid());

        var member = VKTenantUser.Create(
            tenantId, userId, _now, VKTenantRole.Member, VKTenantMemberStatus.Invited,
            department: "Engineering", jobTitle: "SDE", memberAlias: "dev1", invitedBy: inviterId).Value!;

        member.Role.Should().Be(VKTenantRole.Member);
        member.Status.Should().Be(VKTenantMemberStatus.Invited);
        member.DomainEvents.Should().ContainSingle(e => e is VKUserJoinedTenantEvent);

        // Idempotent ChangeRole
        member.ChangeRole(VKTenantRole.Member, _now.AddMinutes(1)).Should().BeSuccess();
        member.DomainEvents.Should().HaveCount(1);

        // Actual ChangeRole
        member.ChangeRole(VKTenantRole.Admin, _now.AddMinutes(2)).Should().BeSuccess();
        member.Role.Should().Be(VKTenantRole.Admin);
        member.DomainEvents.Should().Contain(e => e is VKTenantUserRoleChangedEvent);

        // UpdateProfile
        member.UpdateProfile("Platform", "Staff Engineer", "staff1", _now.AddMinutes(3)).Should().BeSuccess();
        member.Department.Should().Be("Platform");
        member.JobTitle.Should().Be("Staff Engineer");
        member.MemberAlias.Should().Be("staff1");

        // Activate & Suspend
        member.Activate(_now.AddMinutes(4)).Should().BeSuccess();
        member.Status.Should().Be(VKTenantMemberStatus.Active);

        member.Suspend(_now.AddMinutes(5)).Should().BeSuccess();
        member.Status.Should().Be(VKTenantMemberStatus.Suspended);
        member.DomainEvents.Should().Contain(e => e is VKTenantUserSuspendedEvent);
    }

    [Fact]
    public void Rehydrate_RestoresStateWithoutDomainEvents()
    {
        var member = VKTenantUser.Rehydrate(
            new VKTenantId(Guid.NewGuid()), new VKUserId(Guid.NewGuid()),
            VKTenantRole.Owner, VKTenantMemberStatus.Active,
            "Exec", "CTO", "boss", null, _now, _now, null);

        member.Role.Should().Be(VKTenantRole.Owner);
        member.UpdatedAt.Should().Be(_now);
        member.DomainEvents.Should().BeEmpty();
    }
}
