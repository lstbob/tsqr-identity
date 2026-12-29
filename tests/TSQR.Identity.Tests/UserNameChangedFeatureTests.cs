using Microsoft.Extensions.Logging;
using TSQR.Common.Errors;
using TSQR.Common.Results;
using TSQR.Identity.Application.Commands.Profile;
using TSQR.Identity.Application.Commands.Users;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class UserNameChangedFeatureTests
{
    private readonly List<string> _journal = [];
    private readonly Guid _userGuid = Guid.NewGuid();
    private readonly string _userId;
    private readonly FakeProfiles _profiles;
    private readonly FakeAdminUsers _admin;
    private readonly FakeCrossDomainEventBus _bus;
    private readonly FakeUnitOfWork _uow;
    private readonly RecordingLogger<UpdateProfileCommandHandler> _log = new();

    public UserNameChangedFeatureTests()
    {
        _userId = _userGuid.ToString();
        _profiles = new FakeProfiles { Journal = _journal };
        _admin = new FakeAdminUsers { Journal = _journal };
        _bus = new FakeCrossDomainEventBus { Journal = _journal };
        _uow = new FakeUnitOfWork { Journal = _journal };
        Store("Ada", "Lovelace", 0);
    }

    private void Store(string? first, string? last, int version, string? bio = null)
    {
        var profile = UserProfile.Rehydrate(
            _userId, first, last, null, bio, DateTime.UtcNow, DateTime.UtcNow,
            null, null, null, null, null, null, null, nameVersion: version);
        _profiles.Stored = profile;
        _admin.Stored = profile;
    }

    private Task<Result> UserUpdatesAsync(string? first, string? last, string? bio = null) =>
        new UpdateProfileCommandHandler(_profiles, _bus, _uow, new TestCurrentUser(_userId), _log)
            .ExecuteAsync(new UpdateProfileCommand(_userId, first, last, bio));

    private Task<Result> AdminUpdatesAsync(string? first, string? last) =>
        new UpdateUserCommandHandler(_admin, _bus, _uow, new TestCurrentUser("admin-1"))
            .ExecuteAsync(new UpdateUserCommand(_userId, first, last));

    private UserNameChanged SingleEvent() => Assert.IsType<UserNameChanged>(Assert.Single(_bus.Published));

    private void AssertEvent(string fullName, int version)
    {
        var e = SingleEvent();
        Assert.Equal(_userGuid, e.UserId);
        Assert.Equal(fullName, e.FullName);
        Assert.Equal(version, e.NameVersion);
    }

    [Fact]
    public async Task A_changed_name_is_stored_and_recorded_in_one_transaction()
    {
        var result = await UserUpdatesAsync("Augusta", null);

        Assert.True(result.IsSuccess);
        var stored = _profiles.Stored!;
        Assert.Equal("Augusta", stored.FirstName);
        Assert.Equal("Lovelace", stored.LastName);
        Assert.Equal(1, stored.NameVersion);
        AssertEvent("Augusta Lovelace", 1);
        Assert.Equal(["saveProfile", "publish", "commit"], _journal);
        Assert.Equal(1, _uow.SaveCount);
    }

    [Fact]
    public async Task A_profile_with_a_first_name_only_publishes_the_first_name_alone()
    {
        Store("Plato", null, 0);

        await UserUpdatesAsync("Aristotle", null);

        AssertEvent("Aristotle", 1);
    }

    [Fact]
    public async Task The_same_names_change_nothing()
    {
        var result = await UserUpdatesAsync("Ada", "Lovelace");

        Assert.True(result.IsSuccess);
        Assert.Equal(0, _profiles.Stored!.NameVersion);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_bio_only_update_keeps_the_name_version()
    {
        var result = await UserUpdatesAsync(null, null, "Mathematician");

        Assert.True(result.IsSuccess);
        Assert.Equal(0, _profiles.Stored!.NameVersion);
        Assert.Equal("Mathematician", _profiles.Stored.Bio);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_different_split_of_the_same_full_name_changes_nothing()
    {
        Store("Ann Marie", "Lee", 3);

        await UserUpdatesAsync("Ann", "Marie Lee");

        Assert.Equal(3, _profiles.Stored!.NameVersion);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_profile_without_any_name_publishes_nothing()
    {
        Store(null, null, 0);

        await UserUpdatesAsync(null, null, "Hello");

        Assert.Equal(0, _profiles.Stored!.NameVersion);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task An_administrators_name_change_is_published_too()
    {
        var result = await AdminUpdatesAsync(null, "King");

        Assert.True(result.IsSuccess);
        var stored = _admin.Stored!;
        Assert.Equal("Ada", stored.FirstName);
        Assert.Equal("King", stored.LastName);
        Assert.Equal(1, stored.NameVersion);
        AssertEvent("Ada King", 1);
        Assert.Equal(["saveName", "publish", "commit"], _journal);
        Assert.Equal(1, _uow.SaveCount);
    }

    [Fact]
    public async Task An_administrators_update_without_a_name_change_publishes_nothing()
    {
        var result = await AdminUpdatesAsync("Ada", null);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, _admin.Stored!.NameVersion);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task A_concurrent_change_leads_to_a_conflict_and_no_message()
    {
        _profiles.SaveResult = Result.Failure(new ConflictError("Profile", "The profile changed."));

        var result = await UserUpdatesAsync("Augusta", null);

        Assert.IsType<ConflictError>(result.Error);
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task An_invalid_name_is_rejected_without_a_message()
    {
        var result = await UserUpdatesAsync("", null);

        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Ada", _profiles.Stored!.FirstName);
        Assert.Equal(0, _profiles.Stored.NameVersion);
        Assert.Equal(0, _profiles.SaveCount);
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task The_first_name_of_a_user_without_a_stored_profile_is_published()
    {
        _profiles.Stored = null;

        var result = await UserUpdatesAsync("Grace", "Hopper");

        Assert.True(result.IsSuccess);
        var created = Assert.IsType<UserProfile>(_profiles.Created);
        Assert.Equal("Grace", created.FirstName);
        Assert.Equal("Hopper", created.LastName);
        Assert.Equal(1, created.NameVersion);
        AssertEvent("Grace Hopper", 1);
        Assert.Equal(["create", "publish", "commit"], _journal);
    }

    [Fact]
    public async Task The_registration_name_from_AccountConfirmed_does_not_bump_the_version()
    {
        Store(null, null, 0, "bio");
        var logger = new RecordingLogger<AccountConfirmedHandler>();

        await new AccountConfirmedHandler(_profiles, logger).HandleAsync(
            new AccountConfirmed(_userGuid, null, "Grace Hopper"), CancellationToken.None);

        var confirmed = Assert.IsType<UserProfile>(_profiles.Confirmed);
        Assert.Equal("Grace", confirmed.FirstName);
        Assert.Equal("Hopper", confirmed.LastName);
        Assert.Equal(0, confirmed.NameVersion);
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task Logs_name_the_user_by_UserId_only()
    {
        await UserUpdatesAsync("Augusta", null);

        Assert.NotEmpty(_log.Entries);
        Assert.All(_log.Entries, e => Assert.Contains(_userId, e.Text));
        Assert.DoesNotContain(_log.Entries, e =>
            e.Text.Contains("Augusta") || e.Text.Contains("Lovelace") || e.Text.Contains("Ada")
            || e.Text.Contains('@'));
    }

    [Fact]
    public void FullName_joins_first_and_last_name_with_one_space_and_trims()
    {
        Assert.Equal("Ada Lovelace", Profile("Ada", "Lovelace").FullName);
        Assert.Equal("Ada Lovelace", Profile(" Ada ", " Lovelace ").FullName);
        Assert.Equal("Plato", Profile("Plato", null).FullName);
        Assert.Equal("Plato", Profile("Plato", " ").FullName);
        Assert.Null(Profile(null, null).FullName);
    }

    [Fact]
    public void UpdateProfile_bumps_the_name_version_only_when_the_full_name_changes()
    {
        var profile = Profile("Ada", "Lovelace", 4);

        Assert.True(profile.UpdateProfile("Ada", "Lovelace", "bio", "u").IsSuccess);
        Assert.Equal(4, profile.NameVersion);

        Assert.True(profile.UpdateProfile("Augusta", null, null, "u").IsSuccess);
        Assert.Equal(5, profile.NameVersion);

        Assert.True(profile.UpdateProfile(null, null, "other", "u").IsSuccess);
        Assert.Equal(5, profile.NameVersion);

        Assert.True(profile.UpdateProfile("", null, null, "u").IsFailure);
        Assert.Equal("Augusta", profile.FirstName);
        Assert.Equal(5, profile.NameVersion);
    }

    [Fact]
    public void ConfirmAccount_keeps_the_name_version()
    {
        var profile = Profile(null, null, 0);

        Assert.True(profile.ConfirmAccount(null, "Grace Hopper", "u"));

        Assert.Equal("Grace Hopper", profile.FullName);
        Assert.Equal(0, profile.NameVersion);
    }

    private static UserProfile Profile(string? first, string? last, int version = 0) =>
        UserProfile.Rehydrate(
            Guid.NewGuid().ToString(), first, last, null, null, DateTime.UtcNow, DateTime.UtcNow,
            null, null, null, null, null, null, null, nameVersion: version);

    [Fact]
    public async Task An_update_of_a_deleted_profile_returns_not_found_and_stores_nothing()
    {
        _profiles.Stored = null;
        _profiles.Deleted = true;

        var result = await UserUpdatesAsync("Augusta", null);

        Assert.IsType<NotFoundError>(result.Error);
        Assert.Null(_profiles.Created);
        Assert.Empty(_bus.Published);
        Assert.Empty(_journal);
    }

    private sealed class FakeProfiles : IProfileRepository
    {
        public List<string> Journal { get; init; } = [];
        public UserProfile? Stored { get; set; }
        public UserProfile? Created { get; private set; }
        public UserProfile? Confirmed { get; private set; }
        public bool Deleted { get; set; }
        public Result SaveResult { get; set; } = Result.Success();
        public int SaveCount { get; private set; }

        public Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Stored);

        public Task<Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default)
        {
            Journal.Add("saveProfile");
            SaveCount++;
            return Task.FromResult(SaveResult);
        }

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default)
        {
            Journal.Add("create");
            Created = profile;
            return Task.FromResult(true);
        }

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default)
        {
            Confirmed = profile;
            return Task.FromResult(true);
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Stored is not null);

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Deleted);

        public Task<string?> FindEmailHolderAsync(string email, string exceptUserId, CancellationToken ct = default) =>
            Task.FromResult<string?>(null);

        public Task<Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(DateTime cutoff, int limit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAdminUsers : IUserAdminRepository
    {
        public List<string> Journal { get; init; } = [];
        public UserProfile? Stored { get; set; }

        public Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Stored);

        public Task<Result> SaveNameAsync(UserProfile user, CancellationToken ct = default)
        {
            Journal.Add("saveName");
            return Task.FromResult(Result.Success());
        }

        public Task<List<UserProfile>> GetAllAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(UserProfile user, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string userId, string? deletedBy = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
