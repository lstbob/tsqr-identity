using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;
using TSQR.Common.Messaging;
using TSQR.Common.Messaging.RabbitMq;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using TSQR.Identity.Infrastructure.Dapper;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class AccountConfirmedTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    private const string EventName = "AccountConfirmed";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly IdentityDatabaseFixture _fixture = fixture;

    private WebApplicationFactory<Program> WithoutHostedConsumer(Action<IServiceCollection>? configure = null) =>
        _fixture.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RabbitMq:Host", "broker.invalid");
            builder.UseSetting("RabbitMq:User", "dummy-user");
            builder.UseSetting("RabbitMq:Password", "dummy-password");
            builder.ConfigureTestServices(services =>
            {
                foreach (var hosted in services
                             .Where(d => d.ServiceType == typeof(IHostedService)
                                         && (d.ImplementationFactory is not null
                                             || d.ImplementationType?.Assembly.GetName().Name!.StartsWith("TSQR") == true))
                             .ToList())
                    services.Remove(hosted);
                configure?.Invoke(services);
            });
        });

    private static Task<IntegrationEventConsumeOutcome> DeliverAsync(
        WebApplicationFactory<Program> factory, AccountConfirmed integrationEvent) =>
        factory.Services.GetRequiredService<IntegrationEventProcessor>().ProcessAsync(
            new IncomingIntegrationEvent(
                integrationEvent.EventId.ToString(),
                EventName,
                JsonSerializer.SerializeToUtf8Bytes(integrationEvent, Web)),
            CancellationToken.None);

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.org";

    private Task<IReadOnlyDictionary<string, object?>?> ProfileAsync(Guid id) =>
        Db.RowAsync("SELECT * FROM user_profiles WHERE Id = @id", ("id", id));

    private Task<long> InboxRowsAsync(Guid eventId) =>
        Db.ScalarAsync<long>(
            "SELECT COUNT(*) FROM processed_integration_events WHERE event_id = @id AND consumer = 'tsqr-identity'",
            ("id", eventId));

    [Fact]
    public async Task A_confirmation_creates_the_profile_and_a_repeat_changes_nothing()
    {
        await using var factory = WithoutHostedConsumer();
        var userId = Guid.NewGuid();
        var email = NewEmail();
        var confirmed = new AccountConfirmed(userId, email.ToUpperInvariant(), "Grace Hopper");

        Assert.Equal(IntegrationEventConsumeOutcome.Ack, await DeliverAsync(factory, confirmed));
        var first = await ProfileAsync(userId);
        var firstVersion = await Db.ScalarAsync<string>(
            "SELECT xmin::text FROM user_profiles WHERE Id = @id", ("id", userId));
        Assert.Equal(IntegrationEventConsumeOutcome.Ack, await DeliverAsync(factory, confirmed));
        Assert.Equal(
            IntegrationEventConsumeOutcome.Ack,
            await DeliverAsync(factory, confirmed with { EventId = Guid.NewGuid() }));

        Assert.Equal(email, first!["Email"]);
        Assert.Equal(1, first["EmailVersion"]);
        Assert.Equal("Grace", first["FirstName"]);
        Assert.Equal(firstVersion, await Db.ScalarAsync<string>(
            "SELECT xmin::text FROM user_profiles WHERE Id = @id", ("id", userId)));
        Assert.Equal(1, await InboxRowsAsync(confirmed.EventId));
    }

    [Theory]
    [InlineData("same")]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("foreign")]
    public async Task A_registered_user_gets_email_version_1_and_keeps_the_registered_email(string eventEmail)
    {
        await using var factory = WithoutHostedConsumer();
        var userId = Guid.NewGuid();
        var registered = NewEmail();
        var foreign = NewEmail();
        await Db.ExecuteAsync(
            "INSERT INTO user_profiles (Id, FirstName, LastName, Email, EmailVersion) VALUES (@id, 'Ada', 'Lovelace', @e, 0)",
            ("id", userId), ("e", registered));
        await Db.ExecuteAsync(
            "INSERT INTO user_profiles (Id, Email, EmailVersion) VALUES (@id, @e, 1)",
            ("id", Guid.NewGuid()), ("e", foreign));
        var email = eventEmail switch
        {
            "same" => registered,
            "missing" => null,
            "invalid" => "not-an-email",
            _ => foreign,
        };

        var outcome = await DeliverAsync(factory, new AccountConfirmed(userId, email, "Ada Lovelace"));

        Assert.Equal(IntegrationEventConsumeOutcome.Ack, outcome);
        var profile = await ProfileAsync(userId);
        Assert.Equal(registered, profile!["Email"]);
        Assert.Equal(1, profile["EmailVersion"]);
        Assert.Equal("Ada", profile["FirstName"]);
    }

    [Fact]
    public async Task A_suspension_during_the_handling_stays_in_place()
    {
        var userId = await CreateProfileAsync();
        var suspended = false;
        await using var factory = WithoutHostedConsumer(services => Intercept(services, async id =>
        {
            if (suspended)
                return;
            suspended = true;
            await Db.ScalarAsync<Guid>(
                "UPDATE user_profiles SET LockoutEnd = now() + interval '7 days', LockReason = 'abuse', LockedBy = 'admin-1' WHERE Id = @id RETURNING Id",
                ("id", Guid.Parse(id)));
        }));
        var confirmed = new AccountConfirmed(userId, NewEmail(), "Ada Lovelace");

        Assert.Equal(IntegrationEventConsumeOutcome.Retry, await DeliverAsync(factory, confirmed));
        Assert.Equal(0, await InboxRowsAsync(confirmed.EventId));
        Assert.Null((await ProfileAsync(userId))!["Email"]);

        Assert.Equal(IntegrationEventConsumeOutcome.Ack, await DeliverAsync(factory, confirmed));
        var profile = await ProfileAsync(userId);
        Assert.Equal(confirmed.Email, profile!["Email"]);
        Assert.NotNull(profile["LockoutEnd"]);
        Assert.Equal("abuse", profile["LockReason"]);
        Assert.Equal("admin-1", profile["LockedBy"]);
        Assert.Equal("Test profile", profile["Bio"]);
    }

    [Fact]
    public async Task A_profile_that_another_request_creates_during_the_handling_gets_the_email_on_redelivery()
    {
        var userId = Guid.NewGuid();
        var created = false;
        await using var factory = WithoutHostedConsumer(services => Intercept(services, async id =>
        {
            if (created)
                return;
            created = true;
            await Db.ScalarAsync<Guid>(
                "INSERT INTO user_profiles (Id, Bio) VALUES (@id, 'first') RETURNING Id", ("id", Guid.Parse(id)));
        }));
        var confirmed = new AccountConfirmed(userId, NewEmail(), "Ada Lovelace");

        Assert.Equal(IntegrationEventConsumeOutcome.Retry, await DeliverAsync(factory, confirmed));
        Assert.Equal(IntegrationEventConsumeOutcome.Ack, await DeliverAsync(factory, confirmed));

        var profile = await ProfileAsync(userId);
        Assert.Equal(confirmed.Email, profile!["Email"]);
        Assert.Equal("first", profile["Bio"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_email_of_another_profile_is_not_stored(bool holderIsDeleted)
    {
        await using var factory = WithoutHostedConsumer();
        var holder = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var email = NewEmail();
        await DeliverAsync(factory, new AccountConfirmed(holder, email, "First User"));
        if (holderIsDeleted)
            await Db.ScalarAsync<Guid>(
                "UPDATE user_profiles SET DeletedAt = now() WHERE Id = @id RETURNING Id", ("id", holder));

        var outcome = await DeliverAsync(factory, new AccountConfirmed(userId, email, "Second User"));

        Assert.Equal(IntegrationEventConsumeOutcome.Ack, outcome);
        var profile = await ProfileAsync(userId);
        Assert.Null(profile!["Email"]);
        Assert.Equal(0, profile["EmailVersion"]);
        Assert.Equal("Second", profile["FirstName"]);
    }

    [Fact]
    public async Task A_deleted_profile_stays_deleted_without_an_email()
    {
        await using var factory = WithoutHostedConsumer();
        var userId = await CreateProfileAsync();
        await Db.ScalarAsync<Guid>(
            "UPDATE user_profiles SET DeletedAt = now() WHERE Id = @id RETURNING Id", ("id", userId));

        var outcome = await DeliverAsync(factory, new AccountConfirmed(userId, NewEmail(), "Ada Lovelace"));

        Assert.Equal(IntegrationEventConsumeOutcome.Ack, outcome);
        var profile = await ProfileAsync(userId);
        Assert.NotNull(profile!["DeletedAt"]);
        Assert.Null(profile["Email"]);
    }

    [Fact]
    public async Task A_profile_edit_keeps_the_email()
    {
        await using var factory = WithoutHostedConsumer();
        var userId = Guid.NewGuid();
        var email = NewEmail();
        await DeliverAsync(factory, new AccountConfirmed(userId, email, "Ada Lovelace"));

        using var client = ClientFor(TestTokens.CreateWithoutPermissions(userId));
        var response = await client.PutAsJsonAsync("/api/profile", new { bio = "Changed" });

        response.EnsureSuccessStatusCode();
        var profile = await ProfileAsync(userId);
        Assert.Equal("Changed", profile!["Bio"]);
        Assert.Equal(email, profile["Email"]);
        Assert.Equal(1, profile["EmailVersion"]);
    }

    [Fact]
    public async Task An_outbox_message_is_stored_only_with_its_transaction()
    {
        await using var factory = WithoutHostedConsumer();
        var rolledBack = new AccountConfirmed(Guid.NewGuid(), null, null);
        var committed = new AccountConfirmed(Guid.NewGuid(), null, null);

        using (var scope = factory.Services.CreateScope())
        {
            var bus = scope.ServiceProvider.GetRequiredService<ICrossDomainEventBus>();
            var uow = scope.ServiceProvider.GetRequiredService<ISqlUnitOfWork>();
            await bus.PublishAsync(rolledBack);
            await uow.RollbackAsync();
            await bus.PublishAsync(committed);
            await uow.SaveChangesAsync();

            var outbox = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
            var due = await outbox.DequeueAsync(100);
            Assert.Contains(due, m => m.EventId == committed.EventId);
            Assert.DoesNotContain(due, m => m.EventId == rolledBack.EventId);

            await outbox.MarkProcessedAsync(committed.EventId);
            Assert.DoesNotContain(await outbox.DequeueAsync(100), m => m.EventId == committed.EventId);
        }
    }

    [Fact]
    public async Task An_event_from_the_broker_reaches_the_profile()
    {
        await using var broker = new RabbitMqBuilder("rabbitmq:4").Build();
        await broker.StartAsync();
        var uri = new Uri(broker.GetConnectionString());
        var credentials = uri.UserInfo.Split(':');
        await using var factory = _fixture.Api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RabbitMq:Host", uri.Host);
            builder.UseSetting("RabbitMq:Port", uri.Port.ToString());
            builder.UseSetting("RabbitMq:User", credentials[0]);
            builder.UseSetting("RabbitMq:Password", credentials[1]);
        });
        using var client = factory.CreateClient();
        var confirmed = new AccountConfirmed(Guid.NewGuid(), NewEmail(), "Ada Lovelace");

        await using var connection = await new ConnectionFactory { Uri = uri }.CreateConnectionAsync();
        await WaitForQueueAsync(connection);
        await using var channel = await connection.CreateChannelAsync();
        await channel.BasicPublishAsync(
            "tsqr.integration-events",
            EventName,
            mandatory: true,
            new BasicProperties { MessageId = confirmed.EventId.ToString(), Type = EventName },
            JsonSerializer.SerializeToUtf8Bytes(confirmed, Web));

        IReadOnlyDictionary<string, object?>? profile = null;
        for (var attempt = 0; attempt < 120 && profile is null; attempt++)
        {
            await Task.Delay(250);
            profile = await ProfileAsync(confirmed.UserId);
        }

        Assert.Equal(confirmed.Email, profile?["Email"]);
    }

    private static async Task WaitForQueueAsync(IConnection connection)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var channel = await connection.CreateChannelAsync();
                var queue = await channel.QueueDeclarePassiveAsync("tsqr-identity.integration-events");
                if (queue.ConsumerCount > 0)
                    return;
            }
            catch (Exception) when (attempt < 120)
            {
            }

            Assert.True(attempt < 120, "The consumer did not start.");
            await Task.Delay(250);
        }
    }

    private static void Intercept(IServiceCollection services, Func<string, Task> afterRead)
    {
        var original = services.Last(d => d.ServiceType == typeof(IProfileRepository));
        services.Remove(original);
        services.AddScoped<IProfileRepository>(sp => new InterceptingProfiles(
            (IProfileRepository)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!), afterRead));
    }

    private sealed class InterceptingProfiles(IProfileRepository inner, Func<string, Task> afterRead)
        : IProfileRepository
    {
        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(
            DateTime cutoff, int limit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<TSQR.Common.Results.Result> SaveEmailAsync(TSQR.Identity.Domain.Entities.UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        private bool _wasMissing;

        public async Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
        {
            var profile = await inner.GetByIdAsync(userId, ct);
            _wasMissing = profile is null;
            if (!_wasMissing)
                await afterRead(userId);
            return profile;
        }

        public async Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default)
        {
            var deleted = await inner.IsDeletedAsync(userId, ct);
            if (_wasMissing)
                await afterRead(userId);
            return deleted;
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            inner.ExistsAsync(userId, ct);

        public Task<string?> FindEmailHolderAsync(
            string email, string exceptUserId, CancellationToken ct = default) =>
            inner.FindEmailHolderAsync(email, exceptUserId, ct);

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.CreateAsync(profile, ct);

        public Task<TSQR.Common.Results.Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.SaveProfileAsync(profile, ct);

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.ConfirmAccountAsync(profile, ct);

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.UpsertAsync(profile, ct);

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.UpdateAsync(profile, ct);
    }
}
