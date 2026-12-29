using Microsoft.Extensions.Logging;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;

namespace TSQR.Identity.Tests;

public class AccountConfirmedHandlerTests
{
    private readonly FakeProfiles _profiles = new();
    private readonly RecordingLogger _logger = new();
    private readonly Guid _userId = Guid.NewGuid();

    private Task HandleAsync(string? email, string? fullName, Guid? userId = null) =>
        new AccountConfirmedHandler(_profiles, _logger)
            .HandleAsync(new AccountConfirmed(userId ?? _userId, email, fullName), CancellationToken.None);

    private void Store(
        string? firstName = null, string? lastName = null, string? email = null, int emailVersion = 0) =>
        _profiles.Stored = UserProfile.Rehydrate(
            _userId.ToString(), firstName, lastName, null, "bio", DateTime.UtcNow, DateTime.UtcNow,
            null, null, null, null, null, null, null, email, emailVersion);

    [Fact]
    public async Task Creates_a_missing_profile_with_the_normalised_email_and_the_split_name()
    {
        await HandleAsync(" Grace@Example.org ", " Grace  Brewster Hopper ");

        var created = Assert.IsType<UserProfile>(_profiles.Created);
        Assert.Equal("grace@example.org", created.Email);
        Assert.Equal(1, created.EmailVersion);
        Assert.Equal("Grace", created.FirstName);
        Assert.Equal("Brewster Hopper", created.LastName);
    }

    [Fact]
    public async Task Fills_the_email_and_the_name_of_an_existing_profile()
    {
        Store();

        await HandleAsync("ada@example.org", "Ada Lovelace");

        var confirmed = Assert.IsType<UserProfile>(_profiles.Confirmed);
        Assert.Equal("ada@example.org", confirmed.Email);
        Assert.Equal(1, confirmed.EmailVersion);
        Assert.Equal("Ada", confirmed.FirstName);
        Assert.Equal("Lovelace", confirmed.LastName);
        Assert.Null(_profiles.Created);
    }

    [Fact]
    public async Task Keeps_a_newer_email()
    {
        Store("Ada", "Lovelace", "new@example.org", 2);

        await HandleAsync("old@example.org", "Someone Else");

        Assert.Null(_profiles.Confirmed);
        Assert.Equal("new@example.org", _profiles.Stored!.Email);
        Assert.Equal(2, _profiles.Stored.EmailVersion);
    }

    [Theory]
    [InlineData("Augusta", null)]
    [InlineData(null, "King")]
    public async Task Keeps_a_name_that_the_user_chose(string? firstName, string? lastName)
    {
        Store(firstName, lastName);

        await HandleAsync("ada@example.org", "Ada Lovelace");

        Assert.Equal(firstName, _profiles.Confirmed!.FirstName);
        Assert.Equal(lastName, _profiles.Confirmed.LastName);
    }

    [Fact]
    public async Task Does_not_write_a_profile_that_already_holds_the_values()
    {
        Store("Ada", "Lovelace", "ada@example.org", 1);

        await HandleAsync("ada@example.org", "Ada Lovelace");

        Assert.Null(_profiles.Confirmed);
        Assert.Null(_profiles.Created);
    }

    [Fact]
    public async Task Stores_the_profile_without_an_email_that_another_user_holds()
    {
        var holder = Guid.NewGuid().ToString();
        _profiles.EmailHolder = holder;

        await HandleAsync("shared@example.org", "Joan Clarke");

        Assert.Null(_profiles.Created!.Email);
        Assert.Equal(0, _profiles.Created.EmailVersion);
        Assert.Equal("Joan", _profiles.Created.FirstName);
        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning).Text;
        Assert.Contains(_userId.ToString(), warning);
        Assert.Contains(holder, warning);
        Assert.DoesNotContain(_logger.Entries, e => e.Text.Contains("shared@example.org"));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Stores_the_profile_without_an_invalid_email(string? email)
    {
        await HandleAsync(email, "Alan Turing");

        Assert.Null(_profiles.Created!.Email);
        Assert.Equal("Alan", _profiles.Created.FirstName);
        var warning = Assert.Single(_logger.Entries).Text;
        Assert.Contains(_userId.ToString(), warning);
        Assert.DoesNotContain("not-an-email", warning);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("Ada", "Ada")]
    public async Task Accepts_an_incomplete_full_name(string? fullName, string? firstName)
    {
        await HandleAsync("ada@example.org", fullName);

        Assert.Equal(firstName, _profiles.Created!.FirstName);
        Assert.Null(_profiles.Created.LastName);
        Assert.Equal("ada@example.org", _profiles.Created.Email);
    }

    [Fact]
    public async Task Ignores_a_name_that_is_too_long()
    {
        await HandleAsync("ada@example.org", "Ada " + new string('x', 101));

        Assert.Null(_profiles.Created!.FirstName);
        Assert.Null(_profiles.Created.LastName);
        Assert.Equal("ada@example.org", _profiles.Created.Email);
    }

    [Fact]
    public async Task Skips_an_event_without_a_user()
    {
        await HandleAsync("ada@example.org", "Ada Lovelace", Guid.Empty);

        Assert.Null(_profiles.Created);
        Assert.Equal(LogLevel.Warning, Assert.Single(_logger.Entries).Level);
    }

    [Fact]
    public async Task Does_not_revive_a_deleted_profile()
    {
        _profiles.IsDeleted = true;

        await HandleAsync("back@example.org", "Ada Lovelace");

        Assert.Null(_profiles.Created);
        Assert.Null(_profiles.Confirmed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fails_the_delivery_when_the_write_changes_no_row(bool profileExists)
    {
        if (profileExists)
            Store();
        _profiles.WriteSucceeds = false;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => HandleAsync("ada@example.org", "Ada Lovelace"));

        Assert.Contains(_userId.ToString(), error.Message);
        Assert.DoesNotContain("ada@example.org", error.Message);
    }

    [Theory]
    [InlineData("pending@example.org", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("not-an-email", false)]
    [InlineData("taken@example.org", true)]
    public async Task A_pending_registration_is_confirmed_and_keeps_its_registered_email(string? eventEmail, bool heldByAnother)
    {
        Store("Ada", "Lovelace", "pending@example.org", 0);
        if (heldByAnother)
            _profiles.EmailHolder = Guid.NewGuid().ToString();

        await HandleAsync(eventEmail, "Ada Lovelace");

        var confirmed = Assert.IsType<UserProfile>(_profiles.Confirmed);
        Assert.Equal("pending@example.org", confirmed.Email);
        Assert.Equal(1, confirmed.EmailVersion);
        Assert.Null(_profiles.Created);
    }

    private sealed class FakeProfiles : IProfileRepository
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

        public Task<TSQR.Common.Results.Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public UserProfile? Stored { get; set; }
        public UserProfile? Created { get; private set; }
        public UserProfile? Confirmed { get; private set; }
        public string? EmailHolder { get; set; }
        public bool IsDeleted { get; set; }
        public bool WriteSucceeds { get; set; } = true;

        public Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Stored);

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Stored is not null);

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(IsDeleted);

        public Task<string?> FindEmailHolderAsync(
            string email, string exceptUserId, CancellationToken ct = default) =>
            Task.FromResult(EmailHolder);

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default)
        {
            Created = profile;
            return Task.FromResult(WriteSucceeds);
        }

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default)
        {
            Confirmed = profile;
            return Task.FromResult(WriteSucceeds);
        }

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingLogger : ILogger<AccountConfirmedHandler>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
