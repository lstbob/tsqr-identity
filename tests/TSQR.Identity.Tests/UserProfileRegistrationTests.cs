using TSQR.Common.Errors;
using TSQR.Identity.Domain.Entities;
using EmailAddress = TSQR.Identity.Domain.ValueObjects.Email;

namespace TSQR.Identity.Tests;

public class UserProfileRegistrationTests
{
    private const string UserId = "3f2b8a52-6f0e-4f61-9d57-5d1d4a0f7c11";
    private static readonly DateTime Now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    private static EmailAddress Address(string value = " New.Person@Example.org ") =>
        EmailAddress.Create(value, "Email").Value;

    private static UserProfile Rehydrated(string? email, int version, TimeSpan age, string? firstName = "Ada") =>
        UserProfile.Rehydrate(
            UserId, firstName, "Lovelace", null, null, Now - age, Now - age,
            null, null, null, UserId, UserId, null, null, email, version);

    [Fact]
    public void Register_normalises_the_email_sets_version_0_and_splits_the_name()
    {
        var result = UserProfile.Register(UserId, Address(), " Ada  Lovelace ", UserId);

        Assert.True(result.IsSuccess);
        var profile = result.Value;
        Assert.Equal(UserId, profile.Id.Value);
        Assert.Equal("new.person@example.org", profile.Email);
        Assert.Equal(0, profile.EmailVersion);
        Assert.Equal("Ada", profile.FirstName);
        Assert.Equal("Lovelace", profile.LastName);
        Assert.Equal(UserId, profile.CreatedBy);
        Assert.Equal(UserId, profile.UpdatedBy);
        Assert.Null(profile.DeletedAt);
        Assert.False(profile.HasConfirmedEmail);
        Assert.True(profile.IsPendingRegistration);
        Assert.True(DateTime.UtcNow - profile.CreatedAt < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Register_keeps_a_single_name_as_first_name()
    {
        var profile = UserProfile.Register(UserId, Address(), "Madonna", UserId).Value;

        Assert.Equal("Madonna", profile.FirstName);
        Assert.Null(profile.LastName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Register_returns_a_validation_error_for_a_blank_full_name(string? fullName)
    {
        var result = UserProfile.Register(UserId, Address(), fullName!, UserId);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void Register_returns_a_validation_error_for_a_name_part_that_is_too_long()
    {
        var result = UserProfile.Register(UserId, Address(), "Ada " + new string('x', 101), UserId);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void The_registration_lifetime_is_24_hours()
    {
        Assert.Equal(TimeSpan.FromHours(24), UserProfile.RegistrationLifetime);
    }

    [Theory]
    [InlineData("a@example.org", 0, true)]
    [InlineData("a@example.org", 1, false)]
    [InlineData(null, 0, false)]
    public void IsPendingRegistration_is_true_only_for_an_email_with_version_0(string? email, int version, bool pending)
    {
        Assert.Equal(pending, Rehydrated(email, version, TimeSpan.FromHours(1)).IsPendingRegistration);
    }

    [Fact]
    public void A_deleted_profile_is_not_a_pending_registration()
    {
        var profile = UserProfile.Rehydrate(
            UserId, "Ada", null, null, null, Now, Now, null, null, null, null, null, Now, "admin", "a@example.org", 0);

        Assert.False(profile.IsPendingRegistration);
    }

    [Fact]
    public void ExpireRegistration_soft_deletes_the_profile_and_clears_the_email_and_names_after_24_hours()
    {
        var profile = Rehydrated("late@example.org", 0, TimeSpan.FromHours(25));

        var result = profile.ExpireRegistration(Now, "tsqr-identity");

        Assert.True(result.IsSuccess);
        Assert.Equal(Now, profile.DeletedAt);
        Assert.Equal("tsqr-identity", profile.DeletedBy);
        Assert.Null(profile.Email);
        Assert.Null(profile.FirstName);
        Assert.Null(profile.LastName);
        Assert.Equal(Now, profile.UpdatedAt);
        Assert.Equal("tsqr-identity", profile.UpdatedBy);
    }

    [Fact]
    public void ExpireRegistration_returns_a_domain_error_before_24_hours()
    {
        var profile = Rehydrated("young@example.org", 0, TimeSpan.FromHours(23));

        var result = profile.ExpireRegistration(Now, "tsqr-identity");

        Assert.True(result.IsFailure);
        Assert.IsType<DomainError>(result.Error);
        Assert.Null(profile.DeletedAt);
        Assert.Equal("young@example.org", profile.Email);
    }

    [Theory]
    [InlineData("old@example.org", 1)]
    [InlineData(null, 0)]
    public void ExpireRegistration_returns_a_domain_error_for_a_confirmed_profile_and_for_a_profile_without_an_email(
        string? email, int version)
    {
        var profile = Rehydrated(email, version, TimeSpan.FromHours(25));

        var result = profile.ExpireRegistration(Now, "tsqr-identity");

        Assert.True(result.IsFailure);
        Assert.IsType<DomainError>(result.Error);
        Assert.Null(profile.DeletedAt);
        Assert.Equal(email, profile.Email);
    }

    [Fact]
    public void ConfirmAccount_with_no_email_on_a_pending_registration_sets_version_1_and_keeps_the_email()
    {
        var profile = Rehydrated("pending@example.org", 0, TimeSpan.FromHours(1));

        var changed = profile.ConfirmAccount(null, null, "tsqr-autheo");

        Assert.True(changed);
        Assert.Equal("pending@example.org", profile.Email);
        Assert.Equal(1, profile.EmailVersion);
        Assert.True(profile.HasConfirmedEmail);
    }

    [Fact]
    public void ConfirmAccount_with_a_different_valid_email_on_a_pending_registration_keeps_the_registered_email()
    {
        var profile = Rehydrated("a@example.org", 0, TimeSpan.FromHours(1));

        var changed = profile.ConfirmAccount(Address("b@example.org"), null, "tsqr-autheo");

        Assert.True(changed);
        Assert.Equal("a@example.org", profile.Email);
        Assert.Equal(1, profile.EmailVersion);
    }

    [Fact]
    public void ConfirmAccount_with_no_email_on_a_profile_without_an_email_changes_nothing()
    {
        var profile = Rehydrated(null, 0, TimeSpan.FromHours(1));

        var changed = profile.ConfirmAccount(null, null, "tsqr-autheo");

        Assert.False(changed);
        Assert.Null(profile.Email);
        Assert.Equal(0, profile.EmailVersion);
    }
}
