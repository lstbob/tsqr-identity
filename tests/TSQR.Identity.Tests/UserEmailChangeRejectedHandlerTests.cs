using Microsoft.Extensions.Logging;
using TSQR.Common.Errors;
using TSQR.Common.Results;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Tests;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class UserEmailChangeRejectedHandlerTests
{
    private const string Old = "old@example.org";
    private const string New = "new@example.org";

    private readonly Guid _userId = Guid.NewGuid();
    private readonly FakeProfileRepository _profiles = new();
    private readonly FakePendingEmailChangeRepository _pending = new();
    private readonly FakeEmailSender _sender = new();
    private readonly RecordingLogger<UserEmailChangeRejectedHandler> _logger = new();

    private Task HandleAsync(string email = New, int version = 2, Guid? userId = null) =>
        new UserEmailChangeRejectedHandler(_profiles, _pending, _sender, _logger)
            .HandleAsync(
                new UserEmailChangeRejected(userId ?? _userId, email, version),
                CancellationToken.None);

    private UserProfile Stored => _profiles.Created!;

    private void Seed(string? email = New, int version = 2, bool withConfirmedChange = true)
    {
        _profiles.Seed(UserProfile.Rehydrate(
            _userId.ToString(), "Ada", "Lovelace", null, null, DateTime.UtcNow, DateTime.UtcNow,
            null, null, null, null, null, null, null, email, version));
        if (!withConfirmedChange)
            return;
        var change = PendingEmailChange.Create(
            _userId.ToString(), New, "hash", DateTime.UtcNow.AddHours(1)).Value;
        change.Confirm(Old);
        _pending.Items.Add(change);
    }

    [Fact]
    public async Task A_matching_rejection_restores_the_previous_email_raises_the_version_and_notifies()
    {
        Seed();

        await HandleAsync();

        Assert.Equal(Old, Stored.Email);
        Assert.Equal(3, Stored.EmailVersion);
        Assert.Equal(1, _profiles.SaveEmailCount);
        Assert.Equal(Old, Assert.Single(_sender.RejectedNotices));
    }

    [Fact]
    public async Task The_email_of_the_event_is_matched_case_insensitively()
    {
        Seed();

        await HandleAsync(" NEW@Example.org ");

        Assert.Equal(Old, Stored.Email);
        Assert.Equal(3, Stored.EmailVersion);
    }

    [Theory]
    [InlineData(New, 1)]
    [InlineData(New, 3)]
    [InlineData("other@example.org", 2)]
    public async Task A_stale_version_or_another_email_changes_nothing_and_sends_nothing(string email, int version)
    {
        Seed();

        await HandleAsync(email, version);

        Assert.Equal(New, Stored.Email);
        Assert.Equal(2, Stored.EmailVersion);
        Assert.Equal(0, _profiles.SaveEmailCount);
        Assert.Empty(_sender.RejectedNotices);
    }

    [Fact]
    public async Task A_missing_profile_is_ignored()
    {
        await HandleAsync();

        Assert.Equal(0, _profiles.SaveEmailCount);
        Assert.Empty(_sender.RejectedNotices);
    }

    [Fact]
    public async Task A_deleted_profile_is_ignored()
    {
        Seed();
        _profiles.Deleted = true;

        await HandleAsync();

        Assert.Equal(0, _profiles.SaveEmailCount);
        Assert.Empty(_sender.RejectedNotices);
        Assert.Equal(New, Stored.Email);
    }

    [Fact]
    public async Task An_event_without_a_user_is_ignored()
    {
        Seed();

        await HandleAsync(userId: Guid.Empty);

        Assert.Equal(0, _profiles.SaveEmailCount);
        Assert.Equal(New, Stored.Email);
    }

    [Fact]
    public async Task A_missing_confirmed_change_is_ignored()
    {
        Seed(withConfirmedChange: false);

        await HandleAsync();

        Assert.Equal(New, Stored.Email);
        Assert.Equal(2, Stored.EmailVersion);
        Assert.Equal(0, _profiles.SaveEmailCount);
        Assert.Empty(_sender.RejectedNotices);
    }

    [Fact]
    public async Task A_previous_email_held_by_another_profile_is_not_restored()
    {
        Seed();
        _profiles.EmailHolder = Guid.NewGuid().ToString();

        await HandleAsync();

        Assert.Equal(0, _profiles.SaveEmailCount);
        Assert.Equal(New, Stored.Email);
        Assert.Empty(_sender.RejectedNotices);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_save_conflict_throws_so_the_inbox_retries()
    {
        Seed();
        _profiles.SaveEmailResult = Result.Failure(new ConflictError("Profile", "The profile changed."));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => HandleAsync());

        Assert.DoesNotContain(Old, error.Message);
        Assert.DoesNotContain(New, error.Message);
        Assert.Empty(_sender.RejectedNotices);
    }

    [Fact]
    public async Task A_failed_notice_does_not_fail_the_delivery()
    {
        Seed();
        _sender.ThrowOnNotice = true;

        await HandleAsync();

        Assert.Equal(Old, Stored.Email);
        Assert.Equal(3, Stored.EmailVersion);
    }

    [Fact]
    public async Task Log_messages_contain_the_user_id_and_no_email()
    {
        Seed();
        _sender.ThrowOnNotice = true;
        await HandleAsync();
        await HandleAsync("other@example.org", 9);
        _profiles.Deleted = true;
        await HandleAsync();

        Assert.NotEmpty(_logger.Entries);
        Assert.All(_logger.Entries, e => Assert.Contains(_userId.ToString(), e.Text));
        Assert.DoesNotContain(_logger.Entries, e =>
            e.Text.Contains(Old) || e.Text.Contains(New) || e.Text.Contains("other@example.org")
            || e.Text.Contains("Ada") || e.Text.Contains("Lovelace"));
    }
}
