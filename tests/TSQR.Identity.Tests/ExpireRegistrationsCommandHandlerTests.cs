using Microsoft.Extensions.Logging;
using TSQR.Common.Results;
using TSQR.Identity.Application.Commands.Registration;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class ExpireRegistrationsCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeExpiryProfiles _profiles = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly RecordingLogger<ExpireRegistrationsCommandHandler> _logger = new();

    private ExpireRegistrationsCommandHandler Handler() =>
        new(_profiles, _uow, new FixedTimeProvider(Now), _logger);

    private string Seed(string? email, int version, TimeSpan age)
    {
        var id = Guid.NewGuid().ToString();
        var created = Now.UtcDateTime - age;
        _profiles.Seed(UserProfile.Rehydrate(
            id, "Ada", "Lovelace", null, null, created, created, null, null, null, id, id, null, null, email, version));
        return id;
    }

    [Fact]
    public async Task An_unconfirmed_user_expires_after_24_hours()
    {
        var id = Seed("late@example.org", 0, TimeSpan.FromHours(25));

        var result = await Handler().ExecuteAsync(new ExpireRegistrationsCommand());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value);
        var deleted = Assert.Single(_profiles.Deleted);
        Assert.Equal(id, deleted.Id.Value);
        Assert.Equal(Now.UtcDateTime, deleted.DeletedAt);
        Assert.Equal("tsqr-identity", deleted.DeletedBy);
        Assert.Null(deleted.Email);
        Assert.Null(deleted.FirstName);
        Assert.Null(deleted.LastName);
        Assert.Equal(1, _uow.SaveCount);
        Assert.Equal(Now.UtcDateTime - UserProfile.RegistrationLifetime, _profiles.LastCutoff);
    }

    [Fact]
    public async Task The_batch_size_is_the_limit_of_the_query()
    {
        await Handler().ExecuteAsync(new ExpireRegistrationsCommand(7));

        Assert.Equal(7, _profiles.LastLimit);
    }

    [Fact]
    public async Task Each_expired_profile_is_committed_on_its_own_and_young_profiles_are_kept()
    {
        Seed("a@example.org", 0, TimeSpan.FromHours(30));
        Seed("b@example.org", 0, TimeSpan.FromHours(26));
        var young = Seed("young@example.org", 0, TimeSpan.FromHours(23));
        Seed("old@example.org", 1, TimeSpan.FromHours(25));
        Seed(null, 0, TimeSpan.FromHours(25));

        var result = await Handler().ExecuteAsync(new ExpireRegistrationsCommand());

        Assert.Equal(2, result.Value);
        Assert.Equal(2, _profiles.Deleted.Count);
        Assert.DoesNotContain(_profiles.Deleted, p => p.Id.Value == young);
        Assert.Equal(2, _uow.SaveCount);
    }

    [Fact]
    public async Task A_row_version_conflict_is_skipped_and_the_run_continues()
    {
        var first = Seed("a@example.org", 0, TimeSpan.FromHours(30));
        Seed("b@example.org", 0, TimeSpan.FromHours(26));
        _profiles.ConflictOn.Add(first);

        var result = await Handler().ExecuteAsync(new ExpireRegistrationsCommand());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value);
        Assert.Equal(1, _uow.SaveCount);
        Assert.Equal(2, _profiles.DeleteAttempts);
    }

    [Fact]
    public async Task Logs_contain_user_ids_only()
    {
        var id = Seed("late@example.org", 0, TimeSpan.FromHours(25));

        await Handler().ExecuteAsync(new ExpireRegistrationsCommand());

        Assert.NotEmpty(_logger.Entries);
        Assert.Contains(_logger.Entries, e => e.Text.Contains(id));
        Assert.DoesNotContain(
            _logger.Entries,
            e => e.Text.Contains("late@example.org") || e.Text.Contains("Ada") || e.Text.Contains("Lovelace"));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeExpiryProfiles : IProfileRepository
    {
        private readonly Dictionary<string, UserProfile> _items = [];

        public List<UserProfile> Deleted { get; } = [];
        public HashSet<string> ConflictOn { get; } = [];
        public int DeleteAttempts { get; private set; }
        public DateTime? LastCutoff { get; private set; }
        public int? LastLimit { get; private set; }

        public void Seed(UserProfile profile) => _items[profile.Id.Value] = profile;

        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(
            DateTime cutoff, int limit, CancellationToken ct = default)
        {
            LastCutoff = cutoff;
            LastLimit = limit;
            IReadOnlyList<string> ids = _items.Values
                .Where(p => p.DeletedAt is null && p.Email is not null && p.EmailVersion == 0 && p.CreatedAt < cutoff)
                .OrderBy(p => p.CreatedAt)
                .Take(limit)
                .Select(p => p.Id.Value)
                .ToList();
            return Task.FromResult(ids);
        }

        public Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(_items.GetValueOrDefault(userId));

        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default)
        {
            DeleteAttempts++;
            if (ConflictOn.Contains(profile.Id.Value))
                return Task.FromResult(false);
            Deleted.Add(profile);
            return Task.FromResult(true);
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<string?> FindEmailHolderAsync(string email, string exceptUserId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<TSQR.Common.Results.Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
