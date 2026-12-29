using Microsoft.Extensions.Logging;
using TSQR.Common.Results;
using TSQR.Identity.Api.Registration;
using TSQR.Identity.Application.Commands.Registration;
using TSQR.Identity.Domain.Entities;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class AccountExistsNoticeTests
{
    private const string Address = "known@example.org";

    private readonly RegisterUserCommandHandlerTests.FakeRegistrationProfiles _profiles = new();
    private readonly FakeEmailSender _sender = new();
    private readonly RecordingLogger<SendAccountExistsNoticeCommandHandler> _logger = new();

    private Task<Result> SendAsync(string holderId) =>
        new SendAccountExistsNoticeCommandHandler(_profiles, _sender, _logger)
            .ExecuteAsync(new SendAccountExistsNoticeCommand(holderId, Address));

    private string Seed(int version)
    {
        var id = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow;
        _profiles.Seed(UserProfile.Rehydrate(
            id, "Grace", "Hopper", null, null, now, now, null, null, null, id, id, null, null, Address, version));
        return id;
    }

    [Fact]
    public async Task A_confirmed_user_gets_the_notice()
    {
        await SendAsync(Seed(1));

        Assert.Equal(Address, Assert.Single(_sender.AccountExistsNotices));
    }

    [Fact]
    public async Task An_unconfirmed_or_missing_user_gets_no_notice()
    {
        await SendAsync(Seed(0));
        await SendAsync(Guid.NewGuid().ToString());

        Assert.Empty(_sender.AccountExistsNotices);
    }

    [Fact]
    public async Task A_failed_send_is_logged_with_the_user_id_only()
    {
        var holderId = Seed(1);
        _sender.ThrowOnNotice = true;

        Assert.True((await SendAsync(holderId)).IsSuccess);

        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning).Text;
        Assert.Contains(holderId, warning);
        Assert.DoesNotContain(Address, warning);
    }

    [Fact]
    public async Task A_cancelled_send_is_not_swallowed()
    {
        _sender.CancelOnNotice = true;

        await Assert.ThrowsAsync<OperationCanceledException>(() => SendAsync(Seed(1)));
    }

    [Fact]
    public async Task One_user_gets_at_most_one_notice_in_an_hour()
    {
        var clock = new ManualClock();
        var queue = new AccountExistsNoticeQueue(clock);

        queue.Enqueue("user-1", Address);
        queue.Enqueue("user-1", Address);
        queue.Enqueue("user-2", "other@example.org");
        clock.Now += AccountExistsNoticeQueue.MinimumInterval;
        queue.Enqueue("user-1", Address);

        Assert.Equal(["user-1", "user-2", "user-1"], await TakeAsync(queue, 3));
    }

    private static async Task<List<string>> TakeAsync(AccountExistsNoticeQueue queue, int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ids = new List<string>();
        await foreach (var command in queue.ReadAllAsync(timeout.Token))
        {
            ids.Add(command.HolderId);
            if (ids.Count == count)
                break;
        }

        return ids;
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
