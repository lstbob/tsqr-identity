using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TSQR.Common.Interactors;
using TSQR.Common.Results;
using TSQR.Identity.Api.Registration;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.Commands.Registration;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class RegistrationEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly IdentityDatabaseFixture _fixture = fixture;
    private readonly CapturingSender _mail = new();

    private WebApplicationFactory<Program> Factory(int? permitLimit = null) =>
        _fixture.Api.WithWebHostBuilder(builder =>
        {
            if (permitLimit is not null)
                builder.UseSetting("RateLimiting:Register:PermitLimit", permitLimit.Value.ToString());
            builder.ConfigureTestServices(services =>
            {
                foreach (var hosted in services
                             .Where(d => d.ServiceType == typeof(IHostedService)
                                         && (d.ImplementationFactory is not null
                                             || d.ImplementationType?.Assembly.GetName().Name!.StartsWith("TSQR") == true))
                             .ToList())
                    services.Remove(hosted);
                services.AddHostedService<RepeatedRegistrationService>();
                services.AddSingleton<IEmailSender>(_mail);
            });
        });

    private static string Address() => $"{Guid.NewGuid():N}@example.org";

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string? email, string? fullName) =>
        client.PostAsJsonAsync("/api/users/register", new { email, fullName });

    private async Task<Guid> SeedAsync(string? email, int version, int ageHours, string? firstName = "Ada")
    {
        var id = Guid.NewGuid();
        await Db.ExecuteAsync(
            @"INSERT INTO user_profiles (Id, FirstName, LastName, Email, EmailVersion, CreatedAt, UpdatedAt)
              VALUES (@id, @first, 'Lovelace', @email, @version,
                      now() - make_interval(hours => @age), now() - make_interval(hours => @age))",
            ("id", id), ("first", firstName), ("email", email), ("version", version), ("age", ageHours));
        return id;
    }

    private Task<long> ProfilesWithAsync(string email) =>
        Db.ScalarAsync<long>("SELECT COUNT(*) FROM user_profiles WHERE lower(Email) = @e", ("e", email));

    private Task<long> TotalProfilesAsync() => Db.ScalarAsync<long>("SELECT COUNT(*) FROM user_profiles");

    private Task<long> RegisteredOutboxAsync(string? email = null) =>
        email is null
            ? Db.ScalarAsync<long>("SELECT COUNT(*) FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%'")
            : Db.ScalarAsync<long>(
                "SELECT COUNT(*) FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%' AND Payload LIKE @p",
                ("p", $"%{email}%"));

    [Fact]
    public async Task An_anonymous_registration_returns_202_and_stores_the_profile_and_the_outbox_message_without_a_broker()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var email = Address();

        var response = await RegisterAsync(client, "  " + email.ToUpperInvariant() + " ", "Ada Lovelace");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
        var profile = await Db.RowAsync(
            "SELECT Id, Email, EmailVersion, FirstName, LastName, DeletedAt FROM user_profiles WHERE lower(Email) = @e",
            ("e", email));
        Assert.NotNull(profile);
        Assert.Equal(email, profile["Email"]);
        Assert.Equal(0, profile["EmailVersion"]);
        Assert.Equal("Ada", profile["FirstName"]);
        Assert.Equal("Lovelace", profile["LastName"]);
        Assert.Null(profile["DeletedAt"]);
        Assert.Equal(1, await RegisteredOutboxAsync(email));
        var payload = await Db.ScalarAsync<string>(
            "SELECT Payload FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%' AND Payload LIKE @p",
            ("p", $"%{email}%"));
        var published = JsonSerializer.Deserialize<UserRegistered>(payload!, Web)!;
        Assert.Equal((Guid)profile["Id"]!, published.UserId);
        Assert.Equal(email, published.Email);
        Assert.Equal("Ada Lovelace", published.FullName);
        Assert.Equal(1, await Db.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%' AND Payload LIKE @p AND ProcessedOn IS NULL",
            ("p", $"%{email}%")));
        Assert.Empty(_mail.AccountExistsNotices);
    }

    [Fact]
    public async Task New_pending_and_known_addresses_get_the_same_answer()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var fresh = Address();
        var pending = Address();
        var known = Address();
        await SeedAsync(pending, 0, 1);
        await SeedAsync(known, 1, 100);

        var answers = new List<(HttpStatusCode Status, string Body)>();
        foreach (var email in new[] { fresh, pending, known })
        {
            var response = await RegisterAsync(client, email, "Grace Hopper");
            answers.Add((response.StatusCode, await response.Content.ReadAsStringAsync()));
        }

        Assert.Equal(HttpStatusCode.Accepted, answers[0].Status);
        Assert.Equal(string.Empty, answers[0].Body);
        Assert.All(answers, a => Assert.Equal(answers[0], a));
        Assert.Equal(1, await ProfilesWithAsync(fresh));
        Assert.Equal(1, await ProfilesWithAsync(pending));
        Assert.Equal(1, await ProfilesWithAsync(known));
        Assert.Equal(1, await RegisteredOutboxAsync(fresh));
        Assert.Equal(0, await RegisteredOutboxAsync(known));
        Assert.Equal(known, await _mail.NextNoticeAsync());
        Assert.Empty(_mail.AccountExistsNotices);
        Assert.Equal(1, await RegisteredOutboxAsync(pending));
    }

    [Fact]
    public async Task A_second_registration_of_a_pending_address_writes_the_event_again_for_the_same_user()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var pending = Address();
        var id = await SeedAsync(pending, 0, 3);

        Assert.Equal(HttpStatusCode.Accepted, (await RegisterAsync(client, pending, "Other Name")).StatusCode);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await RegisteredOutboxAsync(pending) == 0 && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        var payload = await Db.ScalarAsync<string>(
            "SELECT Payload FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%' AND Payload LIKE @p",
            ("p", $"%{pending}%"));
        var published = JsonSerializer.Deserialize<UserRegistered>(payload!, Web)!;
        Assert.Equal(id, published.UserId);
        Assert.Equal("Ada Lovelace", published.FullName);
        Assert.Equal(DateTime.UtcNow.AddHours(-3), published.OccurredOn.ToUniversalTime(), TimeSpan.FromMinutes(5));
        Assert.Equal(1, await ProfilesWithAsync(pending));
    }

    [Fact]
    public async Task The_answer_does_not_wait_for_the_account_exists_notice()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var known = Address();
        await SeedAsync(known, 1, 100);
        var release = new TaskCompletionSource();
        _mail.Gate = release.Task;

        var response = await RegisterAsync(client, known, "Grace Hopper").WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(_mail.AccountExistsNotices);
        release.SetResult();
        Assert.Equal(known, await _mail.NextNoticeAsync());
    }

    [Fact]
    public async Task A_failed_account_exists_notice_does_not_stop_the_next_one()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var first = Address();
        var second = Address();
        await SeedAsync(first, 1, 100);
        await SeedAsync(second, 1, 100);
        _mail.FailFor = first;

        Assert.Equal(HttpStatusCode.Accepted, (await RegisterAsync(client, first, "Grace Hopper")).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await RegisterAsync(client, second, "Grace Hopper")).StatusCode);

        Assert.Equal(second, await _mail.NextNoticeAsync());
    }

    [Theory]
    [InlineData("", "Ada Lovelace")]
    [InlineData("   ", "Ada Lovelace")]
    [InlineData(null, "Ada Lovelace")]
    [InlineData("not-an-email", "Ada Lovelace")]
    [InlineData("someone@example.org", "")]
    [InlineData("someone@example.org", null)]
    public async Task Invalid_input_returns_400_and_stores_nothing(string? email, string? fullName)
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var profiles = await TotalProfilesAsync();
        var outbox = await RegisteredOutboxAsync();

        var response = await RegisterAsync(client, email, fullName);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(profiles, await TotalProfilesAsync());
        Assert.Equal(outbox, await RegisteredOutboxAsync());
    }

    [Fact]
    public async Task An_email_that_is_too_long_returns_400()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var response = await RegisterAsync(client, new string('a', 195) + "@example.org", "Ada Lovelace");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_password_in_the_request_is_not_stored()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var email = Address();

        var response = await client.PostAsJsonAsync(
            "/api/users/register",
            new { email, fullName = "Ada Lovelace", password = "dummy-secret-1" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
        var profile = await Db.ScalarAsync<string>(
            "SELECT row_to_json(p)::text FROM user_profiles p WHERE lower(Email) = @e", ("e", email));
        Assert.NotNull(profile);
        Assert.DoesNotContain("dummy", profile);
        var outbox = await Db.ScalarAsync<string>(
            "SELECT Payload FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%' AND Payload LIKE @p",
            ("p", $"%{email}%"));
        Assert.NotNull(outbox);
        Assert.DoesNotContain("dummy", outbox);
    }

    [Fact]
    public async Task Parallel_registrations_of_one_address_keep_one_profile_and_publish_one_user()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var email = Address();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RegisterAsync(client, email, "Ada Lovelace")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));
        Assert.Equal(1, await ProfilesWithAsync(email));
        Assert.InRange(await RegisteredOutboxAsync(email), 1, 2);
        Assert.Equal(1, await Db.ScalarAsync<long>(
            "SELECT COUNT(DISTINCT Payload::jsonb ->> 'userId') FROM OutboxMessages WHERE EventType LIKE '%UserRegistered%' AND Payload LIKE @p",
            ("p", $"%{email}%")));
    }

    [Fact]
    public async Task The_third_request_with_a_limit_of_2_returns_429()
    {
        await using var factory = Factory(permitLimit: 2);
        using var client = factory.CreateClient();

        var first = await RegisterAsync(client, Address(), "Ada Lovelace");
        var second = await RegisterAsync(client, Address(), "Ada Lovelace");
        var third = await RegisterAsync(client, Address(), "Ada Lovelace");

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public async Task An_expired_registration_is_deleted_and_its_address_can_be_registered_again()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var expired = Address();
        var young = Address();
        var confirmed = Address();
        var expiredId = await SeedAsync(expired, 0, 25);
        var youngId = await SeedAsync(young, 0, 23);
        var confirmedId = await SeedAsync(confirmed, 1, 25);
        var withoutEmailId = await SeedAsync(null, 0, 25);

        using (var scope = factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider
                .GetRequiredService<IInteractor<ExpireRegistrationsCommand, Result<int>>>();
            var result = await handler.ExecuteAsync(new ExpireRegistrationsCommand());
            Assert.True(result.IsSuccess);
            Assert.True(result.Value >= 1);
        }

        var deleted = await Db.RowAsync(
            "SELECT Email, FirstName, LastName, DeletedAt, DeletedBy FROM user_profiles WHERE Id = @id",
            ("id", expiredId));
        Assert.NotNull(deleted!["DeletedAt"]);
        Assert.Equal("tsqr-identity", deleted["DeletedBy"]);
        Assert.Null(deleted["Email"]);
        Assert.Null(deleted["FirstName"]);
        Assert.Null(deleted["LastName"]);
        foreach (var id in new[] { youngId, confirmedId, withoutEmailId })
            Assert.Null((await Db.RowAsync("SELECT DeletedAt FROM user_profiles WHERE Id = @id", ("id", id)))!["DeletedAt"]);
        Assert.Equal(young, await Db.ScalarAsync<string>("SELECT Email FROM user_profiles WHERE Id = @id", ("id", youngId)));
        Assert.Equal(confirmed, await Db.ScalarAsync<string>("SELECT Email FROM user_profiles WHERE Id = @id", ("id", confirmedId)));

        var response = await RegisterAsync(client, expired, "Ada Lovelace");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var again = await Db.RowAsync(
            "SELECT Id, EmailVersion, DeletedAt FROM user_profiles WHERE lower(Email) = @e", ("e", expired));
        Assert.NotNull(again);
        Assert.NotEqual(expiredId, (Guid)again["Id"]!);
        Assert.Equal(0, again["EmailVersion"]);
        Assert.Null(again["DeletedAt"]);
        Assert.Equal(1, await RegisteredOutboxAsync(expired));
    }

    private sealed class CapturingSender : IEmailSender
    {
        private readonly Channel<string> _sent = Channel.CreateUnbounded<string>();

        public string? FailFor { get; set; }
        public Task Gate { get; set; } = Task.CompletedTask;
        public ConcurrentQueue<string> AccountExistsNotices { get; } = new();

        public async Task<string> NextNoticeAsync()
        {
            await _sent.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(AccountExistsNotices.TryDequeue(out var address));
            return address;
        }

        public async Task SendAccountExistsNoticeAsync(string toEmail, CancellationToken ct = default)
        {
            await Gate.WaitAsync(ct);
            if (toEmail == FailFor)
                throw new InvalidOperationException("SMTP is down.");
            AccountExistsNotices.Enqueue(toEmail);
            _sent.Writer.TryWrite(toEmail);
        }

        public Task SendEmailChangeConfirmationAsync(
            string newEmail, string token, DateTime expiresAt, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task SendEmailChangedNoticeAsync(string oldEmail, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task SendEmailChangeRejectedNoticeAsync(string toEmail, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
