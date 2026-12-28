using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TSQR.Common.Errors;
using TSQR.Common.Results;
using TSQR.Identity.Application.Commands.Profile;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Infrastructure;
using TSQR.Identity.Infrastructure.Options;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class UserEmailChangedFeatureTests
{
    private const string Old = "old@example.org";
    private const string New = "new@example.org";

    private readonly ConfirmFixture _f = new(Old, 1, newEmail: New);
    private readonly RecordingLogger<UserEmailChangeRejectedHandler> _rejectedLog = new();

    private UserEmailChangeRejectedHandler RejectedHandler() =>
        new(_f.Profiles, _f.PendingRepo, _f.Sender, _rejectedLog);

    private Task RejectAsync(string email, int version) =>
        RejectedHandler().HandleAsync(
            new UserEmailChangeRejected(_f.UserGuid, email, version), CancellationToken.None);

    private async Task ConfirmedAtVersion2Async()
    {
        var result = await _f.ConfirmAsync();
        Assert.True(result.IsSuccess);
        _f.Sender.ChangedNotices.Clear();
        _f.Journal.Clear();
    }

    [Fact]
    public async Task Confirming_an_email_change_stores_it_and_records_the_event_in_one_transaction()
    {
        var result = await _f.ConfirmAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(New, _f.Profile.Email);
        Assert.Equal(2, _f.Profile.EmailVersion);
        Assert.Equal(Old, _f.Pending.PreviousEmail);
        var published = Assert.IsType<UserEmailChanged>(Assert.Single(_f.Bus.Published));
        Assert.Equal(_f.UserGuid, published.UserId);
        Assert.Equal(New, published.NewEmail);
        Assert.Equal(2, published.EmailVersion);
        Assert.Equal(["saveEmail", "updatePending", "publish", "commit"], _f.Journal.Take(4));
        Assert.Equal(1, _f.Uow.SaveCount);
    }

    [Fact]
    public async Task An_email_change_works_while_autheo_is_down()
    {
        var result = await _f.ConfirmAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(New, _f.Profile.Email);
        Assert.Equal(2, _f.Profile.EmailVersion);
        Assert.IsType<UserEmailChanged>(Assert.Single(_f.Bus.Published));
    }

    [Fact]
    public void Identity_no_longer_calls_autheo_to_change_an_email()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIdentityInfrastructure(
            "Host=localhost;Database=identity;Username=dummy;Password=dummy", new EmailOptions());

        Assert.DoesNotContain(services, d =>
            d.ServiceType.Name.Contains("Autheo", StringComparison.OrdinalIgnoreCase)
            || d.ImplementationType?.Name.Contains("Autheo", StringComparison.OrdinalIgnoreCase) == true
            || d.ServiceType.FullName?.Contains("Autheo", StringComparison.OrdinalIgnoreCase) == true);

        var types = new[]
        {
            typeof(ChangeEmailCommandHandler).Assembly,
            typeof(TSQR.Identity.Infrastructure.Repositories.ProfileRepository).Assembly,
            typeof(UserProfile).Assembly,
        }.SelectMany(a => a.GetTypes());
        Assert.DoesNotContain(types, t => t.Name.Contains("Autheo", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            typeof(TSQR.Identity.Infrastructure.Repositories.ProfileRepository).Assembly.GetTypes().SelectMany(t => t.GetProperties()),
            p => p.Name == "ServiceCredential");
    }

    [Fact]
    public async Task The_old_address_is_told_about_the_change()
    {
        await _f.ConfirmAsync();

        Assert.Equal(Old, Assert.Single(_f.Sender.ChangedNotices));
        Assert.Null(_f.Sender.Token);
        Assert.Empty(_f.Sender.RejectedNotices);
    }

    [Fact]
    public async Task A_failed_message_to_the_old_address_does_not_undo_the_change()
    {
        _f.Sender.ThrowOnNotice = true;

        var result = await _f.ConfirmAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(New, _f.Profile.Email);
        Assert.Equal(2, _f.Profile.EmailVersion);
    }

    [Fact]
    public async Task An_email_that_another_user_holds_is_refused_at_the_confirmation()
    {
        _f.Profiles.EmailHolder = Guid.NewGuid().ToString();

        var result = await _f.ConfirmAsync();

        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(Old, _f.Profile.Email);
        Assert.Equal(1, _f.Profile.EmailVersion);
        Assert.Empty(_f.Bus.Published);
        Assert.False(_f.Pending.IsConfirmed);
    }

    [Fact]
    public async Task A_concurrent_profile_change_ends_in_a_conflict()
    {
        _f.Profiles.SaveEmailResult = Result.Failure(new ConflictError("Profile", "The profile changed."));

        var result = await _f.ConfirmAsync();

        Assert.IsType<ConflictError>(result.Error);
        Assert.Empty(_f.Bus.Published);
    }

    [Fact]
    public async Task Autheo_refuses_the_current_email_and_identity_restores_the_old_one()
    {
        await ConfirmedAtVersion2Async();

        await RejectAsync(New, 2);

        Assert.Equal(Old, _f.Profile.Email);
        Assert.Equal(3, _f.Profile.EmailVersion);
        Assert.Equal(Old, Assert.Single(_f.Sender.RejectedNotices));
        Assert.Equal(2, _f.Profiles.SaveEmailCount);
    }

    [Theory]
    [InlineData(New, 1)]
    [InlineData("other@example.org", 2)]
    public async Task A_rejection_that_is_not_current_is_ignored(string email, int version)
    {
        await ConfirmedAtVersion2Async();

        await RejectAsync(email, version);

        Assert.Equal(New, _f.Profile.Email);
        Assert.Equal(2, _f.Profile.EmailVersion);
        Assert.Empty(_f.Sender.RejectedNotices);
        Assert.Empty(_f.Sender.ChangedNotices);
    }

    [Fact]
    public async Task A_rejection_for_a_deleted_user_is_ignored()
    {
        await ConfirmedAtVersion2Async();
        var saves = _f.Profiles.SaveEmailCount;
        _f.Profiles.Deleted = true;

        await RejectAsync(New, 2);

        Assert.Equal(saves, _f.Profiles.SaveEmailCount);
        Assert.Equal(New, _f.Profile.Email);
        Assert.Equal(2, _f.Profile.EmailVersion);
        Assert.Empty(_f.Sender.RejectedNotices);
        Assert.Empty(_f.Sender.ChangedNotices);
    }

    [Fact]
    public async Task Logs_name_the_user_by_id_only()
    {
        _f.Sender.ThrowOnNotice = true;

        await _f.ConfirmAsync();
        await RejectAsync(New, 2);

        var entries = _f.Logger.Entries.Concat(_rejectedLog.Entries).ToList();
        Assert.NotEmpty(entries);
        Assert.All(entries, e => Assert.Contains(_f.UserId, e.Text));
        Assert.DoesNotContain(entries, e => e.Text.Contains(Old) || e.Text.Contains(New));
        Assert.DoesNotContain(entries, e => e.Text.Contains("Ada") || e.Text.Contains("Lovelace"));
    }
}
