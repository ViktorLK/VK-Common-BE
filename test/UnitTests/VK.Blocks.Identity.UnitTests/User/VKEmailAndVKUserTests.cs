using VK.Blocks.Core;

namespace VK.Blocks.Identity.UnitTests.User;

public sealed class VKEmailAndVKUserTests : VKUnitTestBase
{
    private readonly DateTimeOffset _now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void VKEmail_Create_WhenNullOrWhitespace_FailsWithEmailRequired(string? input)
    {
        var result = VKEmail.Create(input);

        result.Should().BeFailure(VKUserErrors.EmailRequired);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("no-at.com")]
    [InlineData("user@nodot")]
    [InlineData("user name@example.com")]
    public void VKEmail_Create_WhenMalformed_FailsWithEmailInvalidFormat(string input)
    {
        var result = VKEmail.Create(input);

        result.Should().BeFailure(VKUserErrors.EmailInvalidFormat);
    }

    [Fact]
    public void VKEmail_Create_WhenTooLong_FailsWithEmailInvalidFormat()
    {
        var longEmail = new string('a', 250) + "@example.com";

        var result = VKEmail.Create(longEmail);

        result.Should().BeFailure(VKUserErrors.EmailInvalidFormat);
    }

    [Fact]
    public void VKEmail_Create_NormalizesTrimAndLowercase()
    {
        var result = VKEmail.Create("  Alice.Smith@Example.COM  ");

        result.Should().BeSuccess();
        result.Value!.Value.Should().Be("alice.smith@example.com");
        ((string)result.Value).Should().Be("alice.smith@example.com");
        result.Value.ToString().Should().Be("alice.smith@example.com");
    }

    [Fact]
    public void VKUser_Create_WithoutEmailVerification_StartsActiveAndRaisesCreatedEvent()
    {
        var id = new VKUserId(Guid.NewGuid());
        var email = VKEmail.Create("alice@example.com").Value!;

        var result = VKUser.Create(id, email, _now, displayName: "Alice", requireEmailVerification: false);

        result.Should().BeSuccess();
        var user = result.Value!;
        user.Status.Should().Be(VKUserStatus.Active);
        user.IsEmailConfirmed.Should().BeTrue();
        user.DisplayName.Should().Be("Alice");
        user.CreatedAt.Should().Be(_now);
        user.DomainEvents.Should().ContainSingle(e => e is VKUserCreatedEvent);
    }

    [Fact]
    public void VKUser_Create_WithEmailVerification_StartsPendingAndConfirmEmailActivates()
    {
        var id = new VKUserId(Guid.NewGuid());
        var email = VKEmail.Create("bob@example.com").Value!;

        var user = VKUser.Create(id, email, _now, requireEmailVerification: true).Value!;
        user.Status.Should().Be(VKUserStatus.PendingVerification);
        user.IsEmailConfirmed.Should().BeFalse();

        var later = _now.AddMinutes(5);
        var confirmResult = user.ConfirmEmail(later);

        confirmResult.Should().BeSuccess();
        user.Status.Should().Be(VKUserStatus.Active);
        user.IsEmailConfirmed.Should().BeTrue();
        user.UpdatedAt.Should().Be(later);
        user.DomainEvents.Should().Contain(e => e is VKUserEmailConfirmedEvent);
    }

    [Fact]
    public void VKUser_LifecycleMethods_UpdateProfileSettingsLoginDisableAndActivate()
    {
        var user = VKUser.Create(new VKUserId(Guid.NewGuid()), VKEmail.Create("carol@example.com").Value!, _now).Value!;
        var t1 = _now.AddMinutes(1);
        var t2 = _now.AddMinutes(2);
        var t3 = _now.AddMinutes(3);
        var t4 = _now.AddMinutes(4);

        user.UpdateProfile("Carol", "+81-90-0000-0000", "https://cdn.test/a.png", t1).Should().BeSuccess();
        user.DisplayName.Should().Be("Carol");
        user.PhoneNumber.Should().Be("+81-90-0000-0000");

        var newSettings = VKUserSettings.Default with { TimeZone = "Asia/Tokyo" };
        user.UpdateSettings(newSettings, t2).Should().BeSuccess();
        user.Settings.TimeZone.Should().Be("Asia/Tokyo");

        user.RecordLogin(t3);
        user.LastLoginAt.Should().Be(t3);

        // Disable & verify invariants block mutations
        user.Disable(t4).Should().BeSuccess();
        user.Status.Should().Be(VKUserStatus.Disabled);
        user.Disable(t4).Should().BeFailure(VKUserErrors.UserDisabled);
        user.UpdateProfile("X", null, null, t4).Should().BeFailure(VKUserErrors.UserDisabled);
        user.UpdateSettings(VKUserSettings.Default, t4).Should().BeFailure(VKUserErrors.UserDisabled);

        // Reactivate & idempotent activate
        user.Activate(t4.AddMinutes(1)).Should().BeSuccess();
        user.Status.Should().Be(VKUserStatus.Active);
        int eventCount = user.DomainEvents.Count;
        user.Activate(t4.AddMinutes(2)).Should().BeSuccess();
        user.DomainEvents.Should().HaveCount(eventCount);
    }

    [Fact]
    public void VKUser_Rehydrate_RestoresStateWithoutDomainEvents()
    {
        var id = new VKUserId(Guid.NewGuid());
        var email = VKEmail.Create("rehydrated@example.com").Value!;

        var user = VKUser.Rehydrate(
            id, email, "Rehydrated", null, null, "ext-1",
            VKUserStatus.Disabled, true, false, _now, VKUserSettings.Default, _now, null);

        user.Id.Should().Be(id);
        user.Status.Should().Be(VKUserStatus.Disabled);
        user.UpdatedAt.Should().Be(_now);
        user.DomainEvents.Should().BeEmpty();
    }
}
