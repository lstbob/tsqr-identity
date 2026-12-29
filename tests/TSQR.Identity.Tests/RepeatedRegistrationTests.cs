using Microsoft.Extensions.Logging;
using TSQR.Common.Results;
using TSQR.Identity.Api.Registration;
using TSQR.Identity.Application.Commands.Registration;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class RepeatedRegistrationTests
{
    private const string Address = "known@example.org";

    private readonly RegisterUserCommandHandlerTests.FakeRegistrationProfiles _profiles = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeCrossDomainEventBus _bus = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly RecordingLogger<HandleRepeatedRegistrationCommandHandler> _logger = new();

    private Task<Result> HandleAsync(string holderId) =>
        new HandleRepeatedRegistrationCommandHandler(_profiles, _sender, _bus, _uow, TimeProvider.System, _logger)
            .ExecuteAsync(new HandleRepeatedRegistrationCommand(holderId, Address));

    private string Seed(int version, double ageHours = 1)
    {
        var id = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow.AddHours(-ageHours);
        _profiles.Seed(UserProfile.Rehydrate(
            id, "Grace", "Hopper", null, null, now, now, null, null, null, id, id, null, null, Address, version));
        return id;
    }

    [Fact]
    public async Task A_confirmed_user_gets_the_notice()
    {
        await HandleAsync(Seed(1));

        Assert.Equal(Address, Assert.Single(_sender.AccountExistsNotices));
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task An_unconfirmed_registration_is_published_again_with_the_first_time()
    {
        var holderId = Seed(0, ageHours: 5);

        await HandleAsync(holderId);

        var published = Assert.IsType<UserRegistered>(Assert.Single(_bus.Published));
        Assert.Equal(Guid.Parse(holderId), published.UserId);
        Assert.Equal(Address, published.Email);
        Assert.Equal("Grace Hopper", published.FullName);
        Assert.Equal(DateTimeKind.Utc, published.OccurredOn.Kind);
        Assert.Equal(DateTime.UtcNow.AddHours(-5), published.OccurredOn, TimeSpan.FromMinutes(1));
        Assert.Equal(1, _uow.SaveCount);
        Assert.Contains(holderId, Assert.Single(_logger.Entries).Text);
        Assert.DoesNotContain(_logger.Entries, e => e.Text.Contains(Address) || e.Text.Contains("Grace"));
    }

    [Fact]
    public async Task An_expired_registration_is_not_published_again()
    {
        await HandleAsync(Seed(0, ageHours: 24.1));

        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task An_unconfirmed_or_missing_user_gets_no_notice()
    {
        await HandleAsync(Seed(0));
        await HandleAsync(Guid.NewGuid().ToString());

        Assert.Empty(_sender.AccountExistsNotices);
    }

    [Fact]
    public async Task A_failed_send_is_logged_with_the_user_id_only()
    {
        var holderId = Seed(1);
        _sender.ThrowOnNotice = true;

        Assert.True((await HandleAsync(holderId)).IsSuccess);

        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning).Text;
        Assert.Contains(holderId, warning);
        Assert.DoesNotContain(Address, warning);
    }

    [Fact]
    public async Task A_cancelled_send_is_not_swallowed()
    {
        _sender.CancelOnNotice = true;

        await Assert.ThrowsAsync<OperationCanceledException>(() => HandleAsync(Seed(1)));
    }

    [Fact]
    public async Task One_user_is_handled_at_most_once_in_an_hour()
    {
        var clock = new ManualClock();
        var queue = new RepeatedRegistrationQueue(clock);

        queue.Enqueue("user-1", Address);
        queue.Enqueue("user-1", Address);
        queue.Enqueue("user-2", "other@example.org");
        clock.Now += RepeatedRegistrationQueue.MinimumInterval;
        queue.Enqueue("user-1", Address);

        Assert.Equal(["user-1", "user-2", "user-1"], await TakeAsync(queue, 3));
    }

    private static async Task<List<string>> TakeAsync(RepeatedRegistrationQueue queue, int count)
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
