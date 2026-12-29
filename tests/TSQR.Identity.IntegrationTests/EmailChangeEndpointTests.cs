using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TSQR.Common.Messaging;
using TSQR.Common.Messaging.RabbitMq;
using TSQR.Identity.Api.Dtos;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class EmailChangeEndpointTests(IdentityDatabaseFixture databaseFixture) : IntegrationTestBase(databaseFixture)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly IdentityDatabaseFixture _fixture = databaseFixture;
    private readonly CapturingEmailSender _mail = new();

    private WebApplicationFactory<Program> Factory(Action<IServiceCollection>? configure = null) =>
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
                services.AddSingleton<IEmailSender>(_mail);
                configure?.Invoke(services);
            });
        });

    private static HttpClient Client(WebApplicationFactory<Program> factory, Guid sub)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TestTokens.CreateWithoutPermissions(sub));
        return client;
    }

    private static string Address() => $"{Guid.NewGuid():N}@example.org";

    private async Task<Guid> ProfileWithEmailAsync(string? email, int version)
    {
        var id = await CreateProfileAsync();
        if (email is not null)
            await Db.ExecuteAsync(
                "UPDATE user_profiles SET Email = @e, EmailVersion = @v WHERE Id = @id",
                ("e", email), ("v", version), ("id", id));
        return id;
    }

    private async Task<string> RequestAsync(HttpClient client, string newEmail)
    {
        _mail.Token = null;
        var response = await client.PostAsJsonAsync("/api/profile/email", new EmailChangeRequest(newEmail));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<string>(_mail.Token);
    }

    private Task<HttpResponseMessage> ConfirmAsync(HttpClient client, string newEmail, string token) =>
        client.PostAsJsonAsync("/api/profile/email/confirm", new ConfirmEmailChangeRequest(newEmail, token));

    private Task<long> OutboxCountAsync(Guid userId) =>
        Db.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType LIKE '%UserEmailChanged%' AND Payload LIKE @p",
            ("p", $"%{userId}%"));

    private Task<IReadOnlyDictionary<string, object?>?> ProfileAsync(Guid id) =>
        Db.RowAsync("SELECT Email, EmailVersion FROM user_profiles WHERE Id = @id", ("id", id));

    private static Task<IntegrationEventConsumeOutcome> DeliverAsync(
        WebApplicationFactory<Program> factory, UserEmailChangeRejected rejected) =>
        factory.Services.GetRequiredService<IntegrationEventProcessor>().ProcessAsync(
            new IncomingIntegrationEvent(
                rejected.EventId.ToString(),
                "UserEmailChangeRejected",
                JsonSerializer.SerializeToUtf8Bytes(rejected, Web)),
            CancellationToken.None);

    [Fact]
    public async Task Confirm_with_autheo_unreachable_stores_the_email_writes_one_outbox_row_and_notifies_the_old_address()
    {
        await using var factory = Factory();
        var old = Address();
        var userId = await ProfileWithEmailAsync(old, 1);
        var newEmail = Address();
        using var client = Client(factory, userId);
        var token = await RequestAsync(client, newEmail);

        var response = await ConfirmAsync(client, newEmail, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await ProfileAsync(userId);
        Assert.Equal(newEmail, profile!["Email"]);
        Assert.Equal(2, profile["EmailVersion"]);
        Assert.Equal(old, await Db.ScalarAsync<string>(
            "SELECT PreviousEmail FROM pending_email_changes WHERE UserId = @id AND IsConfirmed", ("id", userId)));
        Assert.Equal(1, await OutboxCountAsync(userId));
        var payload = await Db.ScalarAsync<string>(
            "SELECT Payload FROM OutboxMessages WHERE EventType LIKE '%UserEmailChanged%' AND Payload LIKE @p",
            ("p", $"%{userId}%"));
        var published = JsonSerializer.Deserialize<UserEmailChanged>(payload!, Web)!;
        Assert.Equal(userId, published.UserId);
        Assert.Equal(newEmail, published.NewEmail);
        Assert.Equal(2, published.EmailVersion);
        Assert.Equal(old, Assert.Single(_mail.ChangedNotices));
    }

    [Fact]
    public async Task A_confirm_to_an_email_that_another_profile_holds_returns_400_and_writes_no_outbox_row()
    {
        await using var factory = Factory();
        var old = Address();
        var userId = await ProfileWithEmailAsync(old, 1);
        var newEmail = Address();
        using var client = Client(factory, userId);
        var token = await RequestAsync(client, newEmail);
        await ProfileWithEmailAsync(newEmail, 1);

        var response = await ConfirmAsync(client, newEmail, token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await OutboxCountAsync(userId));
        var profile = await ProfileAsync(userId);
        Assert.Equal(old, profile!["Email"]);
        Assert.Equal(1, profile["EmailVersion"]);
        Assert.Empty(_mail.ChangedNotices);
    }

    [Fact]
    public async Task A_concurrent_profile_change_during_the_confirmation_returns_409_and_writes_no_outbox_row()
    {
        var bumped = false;
        await using var factory = Factory(services =>
        {
            var original = services.Last(d => d.ServiceType == typeof(IProfileRepository));
            services.Remove(original);
            services.AddScoped<IProfileRepository>(sp => new BumpingProfiles(
                (IProfileRepository)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!),
                async id =>
                {
                    if (bumped)
                        return;
                    bumped = true;
                    await Db.ExecuteAsync(
                        "UPDATE user_profiles SET Bio = 'changed meanwhile' WHERE Id = @id", ("id", Guid.Parse(id)));
                }));
        });
        var old = Address();
        var userId = await ProfileWithEmailAsync(old, 1);
        var newEmail = Address();
        using var client = Client(factory, userId);
        var token = await RequestAsync(client, newEmail);

        var response = await ConfirmAsync(client, newEmail, token);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, await OutboxCountAsync(userId));
        var profile = await ProfileAsync(userId);
        Assert.Equal(old, profile!["Email"]);
        Assert.Equal(1, profile["EmailVersion"]);
        Assert.False(await Db.ScalarAsync<bool>(
            "SELECT IsConfirmed FROM pending_email_changes WHERE UserId = @id", ("id", userId)));
    }

    [Fact]
    public async Task A_rejection_restores_the_email_in_the_database_and_a_stale_one_does_not()
    {
        await using var factory = Factory();
        var old = Address();
        var userId = await ProfileWithEmailAsync(old, 1);
        var newEmail = Address();
        using var client = Client(factory, userId);
        var token = await RequestAsync(client, newEmail);
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(client, newEmail, token)).StatusCode);

        var stale = new UserEmailChangeRejected(userId, newEmail, 1);
        Assert.Equal(IntegrationEventConsumeOutcome.Ack, await DeliverAsync(factory, stale));
        var unchanged = await ProfileAsync(userId);
        Assert.Equal(newEmail, unchanged!["Email"]);
        Assert.Equal(2, unchanged["EmailVersion"]);
        Assert.Empty(_mail.RejectedNotices);

        var current = new UserEmailChangeRejected(userId, newEmail, 2);
        Assert.Equal(IntegrationEventConsumeOutcome.Ack, await DeliverAsync(factory, current));
        var restored = await ProfileAsync(userId);
        Assert.Equal(old, restored!["Email"]);
        Assert.Equal(3, restored["EmailVersion"]);
        Assert.Equal(old, Assert.Single(_mail.RejectedNotices));
        Assert.Equal(1, await OutboxCountAsync(userId));
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public Task SendAccountExistsNoticeAsync(string toEmail, CancellationToken ct = default) =>
            Task.CompletedTask;

        public string? Token { get; set; }
        public List<string> ChangedNotices { get; } = [];
        public List<string> RejectedNotices { get; } = [];

        public Task SendEmailChangeConfirmationAsync(
            string newEmail, string token, DateTime expiresAt, CancellationToken ct = default)
        {
            Token = token;
            return Task.CompletedTask;
        }

        public Task SendEmailChangedNoticeAsync(string oldEmail, CancellationToken ct = default)
        {
            ChangedNotices.Add(oldEmail);
            return Task.CompletedTask;
        }

        public Task SendEmailChangeRejectedNoticeAsync(string toEmail, CancellationToken ct = default)
        {
            RejectedNotices.Add(toEmail);
            return Task.CompletedTask;
        }
    }

    private sealed class BumpingProfiles(IProfileRepository inner, Func<string, Task> afterRead)
        : IProfileRepository
    {
        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(
            DateTime cutoff, int limit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public async Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
        {
            var profile = await inner.GetByIdAsync(userId, ct);
            if (profile is not null)
                await afterRead(userId);
            return profile;
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            inner.ExistsAsync(userId, ct);

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            inner.IsDeletedAsync(userId, ct);

        public Task<string?> FindEmailHolderAsync(
            string email, string exceptUserId, CancellationToken ct = default) =>
            inner.FindEmailHolderAsync(email, exceptUserId, ct);

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.CreateAsync(profile, ct);

        public Task<TSQR.Common.Results.Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.SaveProfileAsync(profile, ct);

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.ConfirmAccountAsync(profile, ct);

        public Task<TSQR.Common.Results.Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.SaveEmailAsync(profile, ct);

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.UpsertAsync(profile, ct);

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            inner.UpdateAsync(profile, ct);
    }
}
