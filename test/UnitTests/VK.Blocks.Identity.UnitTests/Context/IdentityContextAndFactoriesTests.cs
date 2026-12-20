using System.Security.Claims;
using Moq;
using VK.Blocks.Core;
using VK.Blocks.Identity.Common.Internal;
using VK.Blocks.Identity.Context.Internal;
using VK.Blocks.Identity.User.Internal;

namespace VK.Blocks.Identity.UnitTests.Context;

public sealed class IdentityContextAndFactoriesTests : VKUnitTestBase
{
    [Fact]
    public async Task DefaultUserClaimsPrincipalFactory_CreatesClaimsWithTenantRoleWhenMemberExists()
    {
        var tenantId = new VKTenantId(Guid.NewGuid());
        var userId = new VKUserId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var user = VKUser.Create(userId, VKEmail.Create("alice@vk.test").Value!, now, displayName: "Alice").Value!;
        var membership = VKTenantUser.Create(tenantId, userId, now, VKTenantRole.Admin).Value!;

        var repoMock = new Mock<IVKIdentityTenantUserRepository>();
        repoMock.Setup(r => r.FindAsync(tenantId, userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(VKResult<VKTenantUser?>.Success(membership));

        var factory = new DefaultUserClaimsPrincipalFactory(repoMock.Object);

        var result = await factory.CreateAsync(user, tenantId);

        result.Should().BeSuccess();
        var principal = result.Value!;
        principal.FindFirst(VKClaimConstants.UserId)?.Value.Should().Be(userId.ToString());
        principal.FindFirst(ClaimTypes.Email)?.Value.Should().Be("alice@vk.test");
        principal.FindFirst(ClaimTypes.Name)?.Value.Should().Be("Alice");
        principal.FindFirst(VKClaimConstants.TenantId)?.Value.Should().Be(tenantId.ToString());
        principal.FindFirst(VKClaimConstants.Role)?.Value.Should().Be(nameof(VKTenantRole.Admin));
        principal.IsInRole(nameof(VKTenantRole.Admin)).Should().BeTrue();
    }

    [Fact]
    public async Task DefaultUserClaimsPrincipalFactory_WhenDefaultTenant_SkipsRepositoryLookup()
    {
        var user = VKUser.Create(new VKUserId(Guid.NewGuid()), VKEmail.Create("no-tenant@vk.test").Value!, DateTimeOffset.UtcNow).Value!;
        var repoMock = new Mock<IVKIdentityTenantUserRepository>();
        var factory = new DefaultUserClaimsPrincipalFactory(repoMock.Object);

        var result = await factory.CreateAsync(user, VKTenantId.Default);

        result.Should().BeSuccess();
        repoMock.Verify(r => r.FindAsync(It.IsAny<VKTenantId>(), It.IsAny<VKUserId>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void DefaultUserContext_ReadsClaimsDeduplicatesRolesAndHandlesFindClaimValue()
    {
        var userId = new VKUserId(Guid.NewGuid());
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Bob"),
            new(ClaimTypes.Email, "bob@vk.test"),
            new(VKClaimConstants.Role, "Admin"),
            new(ClaimTypes.Role, "Admin"),
            new(ClaimTypes.Role, "Auditor"),
            new("custom_scope", "read:all")
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));

        var ctx = new DefaultUserContext(userId, principal);

        ctx.UserId.Should().Be(userId);
        ctx.DisplayName.Should().Be("Bob");
        ctx.Email.Should().Be("bob@vk.test");
        ctx.Roles.Should().BeEquivalentTo(["Admin", "Auditor"]);
        ctx.Claims.Should().HaveCount(6);
        ctx.FindClaimValue("custom_scope").Should().Be("read:all");
        ctx.FindClaimValue("   ").Should().BeNull();
    }

    [Fact]
    public void UserContextAccessor_ReturnsAnonymousWhenAmbientContextUnset()
    {
        var accessor = new UserContextAccessor();

        accessor.UserId.Should().Be(VKUserId.Anonymous);
        accessor.DisplayName.Should().BeNull();
        accessor.Email.Should().BeNull();
        accessor.Roles.Should().BeEmpty();
        accessor.Claims.Should().BeEmpty();
        accessor.FindClaimValue("any").Should().BeNull();
    }

    [Fact]
    public void DefaultIdentityModelFactory_UsesInjectedGuidGeneratorAndTimeProvider()
    {
        var guidGen = new VKFakeGuidGenerator();
        var timeProvider = new VKFakeTimeProvider();
        var factory = new DefaultIdentityModelFactory(guidGen, timeProvider);

        var email = VKEmail.Create("factory@vk.test").Value!;
        var userRes = factory.CreateUser(email, displayName: "Factory User");
        userRes.Should().BeSuccess();
        userRes.Value!.CreatedAt.Should().Be(timeProvider.GetUtcNow());

        var tenantRes = factory.CreateTenant("factory-tenant", userRes.Value.Id);
        tenantRes.Should().BeSuccess();
        tenantRes.Value!.CreatedAt.Should().Be(timeProvider.GetUtcNow());

        var memberRes = factory.CreateTenantUser(tenantRes.Value.Id, userRes.Value.Id, VKTenantRole.Owner);
        memberRes.Should().BeSuccess();
        memberRes.Value!.JoinedAt.Should().Be(timeProvider.GetUtcNow());
    }
}
