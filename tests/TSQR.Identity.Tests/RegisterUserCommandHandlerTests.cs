using Microsoft.Extensions.Logging;
using TSQR.Common.Errors;
using TSQR.Identity.Application.Commands.Registration;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using static TSQR.Identity.Tests.EmailChangeTests;

namespace TSQR.Identity.Tests;

public class RegisterUserCommandHandlerTests
{
    private readonly FakeRegistrationProfiles _profiles = new();
    private readonly FakeCrossDomainEventBus _bus = new();
    private readonly FakeEmailSender _sender = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly RecordingLogger<RegisterUserCommandHandler> _logger = new();

    private RegisterUserCommandHandler Handler() => new(_profiles, _bus, _sender, _uow, _logger);

    private static UserProfile Holder(string id, string email, int version, TimeSpan age) =>
        UserProfile.Rehydrate(
            id, "Grace", "Hopper", null, null, DateTime.UtcNow - age, DateTime.UtcNow - age,
            null, null, null, id, id, null, null, email, version);

    private string SeedConfirmed(string email)
    {
        var id = Guid.NewGuid().ToString();
        _profiles.Seed(Holder(id, email, 1, TimeSpan.FromDays(30)));
        return id;
    }

    private string SeedPending(string email)
    {
        var id = Guid.NewGuid().ToString();
        _profiles.Seed(Holder(id, email, 0, TimeSpan.FromHours(1)));
        return id;
    }

    [Fact]
    public async Task A_new_address_is_registered_as_an_unconfirmed_user()
    {
        var result = await Handler().ExecuteAsync(new RegisterUserCommand(" New.Person@Example.org ", "Ada Lovelace"));

        Assert.True(result.IsSuccess);
        var profile = Assert.IsType<UserProfile>(_profiles.Registered);
        Assert.Equal("new.person@example.org", profile.Email);
        Assert.Equal("Ada", profile.FirstName);
        Assert.Equal("Lovelace", profile.LastName);
        Assert.Equal(0, profile.EmailVersion);
        Assert.True(Guid.TryParse(profile.Id.Value, out var userId));
        var published = Assert.IsType<UserRegistered>(Assert.Single(_bus.Published));
        Assert.Equal(userId, published.UserId);
        Assert.Equal("new.person@example.org", published.Email);
        Assert.Equal("Ada Lovelace", published.FullName);
        Assert.Equal(1, _uow.SaveCount);
        Assert.Empty(_sender.AccountExistsNotices);
    }

    [Fact]
    public async Task A_single_name_is_published_as_the_full_name()
    {
        await Handler().ExecuteAsync(new RegisterUserCommand("single@example.org", "Madonna"));

        Assert.Equal("Madonna", Assert.IsType<UserRegistered>(Assert.Single(_bus.Published)).FullName);
    }

    [Fact]
    public async Task A_known_confirmed_address_gets_an_account_exists_notice_and_nothing_is_stored()
    {
        SeedConfirmed("known@example.org");

        var result = await Handler().ExecuteAsync(new RegisterUserCommand("known@example.org", "Grace Hopper"));

        Assert.True(result.IsSuccess);
        Assert.Equal("known@example.org", Assert.Single(_sender.AccountExistsNotices));
        Assert.Null(_profiles.Registered);
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task The_notice_goes_to_the_normalised_address()
    {
        SeedConfirmed("known@example.org");

        await Handler().ExecuteAsync(new RegisterUserCommand("  KNOWN@Example.org ", "Grace Hopper"));

        Assert.Equal("known@example.org", Assert.Single(_sender.AccountExistsNotices));
    }

    [Fact]
    public async Task An_address_of_an_unconfirmed_user_gets_nothing()
    {
        SeedPending("pending@example.org");

        var result = await Handler().ExecuteAsync(new RegisterUserCommand("pending@example.org", "Alan Turing"));

        Assert.True(result.IsSuccess);
        Assert.Empty(_sender.AccountExistsNotices);
        Assert.Null(_profiles.Registered);
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task A_failing_account_exists_notice_does_not_change_the_result_and_the_log_names_only_the_user_id()
    {
        var holderId = SeedConfirmed("known@example.org");
        _sender.ThrowOnNotice = true;

        var result = await Handler().ExecuteAsync(new RegisterUserCommand("known@example.org", "Grace Hopper"));

        Assert.True(result.IsSuccess);
        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning).Text;
        Assert.Contains(holderId, warning);
        Assert.DoesNotContain(_logger.Entries, e => e.Text.Contains("known@example.org"));
        Assert.DoesNotContain(_logger.Entries, e => e.Text.Contains("Grace") || e.Text.Contains("Hopper"));
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
    }

    [Fact]
    public async Task A_cancelled_notice_is_not_swallowed()
    {
        SeedConfirmed("known@example.org");
        _sender.CancelOnNotice = true;

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => Handler().ExecuteAsync(new RegisterUserCommand("known@example.org", "Grace Hopper")));
    }

    [Fact]
    public async Task A_lost_insert_race_returns_success_without_an_event_or_a_commit()
    {
        _profiles.TryRegisterResult = false;

        var result = await Handler().ExecuteAsync(new RegisterUserCommand("race@example.org", "Ada Lovelace"));

        Assert.True(result.IsSuccess);
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
        Assert.Empty(_sender.AccountExistsNotices);
    }

    [Theory]
    [InlineData("", "Ada Lovelace", "Email")]
    [InlineData("   ", "Ada Lovelace", "Email")]
    [InlineData(null, "Ada Lovelace", "Email")]
    [InlineData("not-an-email", "Ada Lovelace", "Email")]
    [InlineData("someone@example.org", "", "FullName")]
    [InlineData("someone@example.org", "   ", "FullName")]
    [InlineData("someone@example.org", null, "FullName")]
    public async Task Invalid_input_returns_a_validation_error_before_any_lookup(
        string? email, string? fullName, string field)
    {
        var result = await Handler().ExecuteAsync(new RegisterUserCommand(email, fullName));

        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(field, error.Code);
        Assert.Equal(0, _profiles.Calls);
        Assert.Empty(_bus.Published);
        Assert.Equal(0, _uow.SaveCount);
        Assert.Empty(_sender.AccountExistsNotices);
    }

    [Fact]
    public async Task An_email_that_is_too_long_returns_a_validation_error()
    {
        var email = new string('a', 195) + "@example.org";

        var result = await Handler().ExecuteAsync(new RegisterUserCommand(email, "Ada Lovelace"));

        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(0, _profiles.Calls);
    }

    [Fact]
    public async Task Logs_never_contain_the_email_or_the_name_and_name_the_user_by_id()
    {
        await Handler().ExecuteAsync(new RegisterUserCommand("private@example.org", "Ada Lovelace"));
        var userId = _profiles.Registered!.Id.Value;

        Assert.NotEmpty(_logger.Entries);
        Assert.All(_logger.Entries, e => Assert.Contains(userId, e.Text));
        Assert.DoesNotContain(
            _logger.Entries,
            e => e.Text.Contains("private@example.org") || e.Text.Contains("Ada") || e.Text.Contains("Lovelace"));
    }

    [Fact]
    public async Task A_password_member_is_not_part_of_the_command()
    {
        var members = typeof(RegisterUserCommand).GetProperties().Select(p => p.Name);

        Assert.DoesNotContain(members, m => m.Contains("Password", StringComparison.OrdinalIgnoreCase));
        await Task.CompletedTask;
    }

    internal sealed class FakeRegistrationProfiles : IProfileRepository
    {
        private readonly Dictionary<string, UserProfile> _items = [];

        public UserProfile? Registered { get; private set; }
        public bool TryRegisterResult { get; set; } = true;
        public int Calls { get; private set; }

        public void Seed(UserProfile profile) => _items[profile.Id.Value] = profile;

        public Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(_items.GetValueOrDefault(userId));
        }

        public Task<string?> FindEmailHolderAsync(string email, string exceptUserId, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(_items.Values
                .FirstOrDefault(p => p.Email == email && p.Id.Value != exceptUserId)?.Id.Value);
        }

        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default)
        {
            Calls++;
            if (TryRegisterResult)
                Registered = profile;
            return Task.FromResult(TryRegisterResult);
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<TSQR.Common.Results.Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(
            DateTime cutoff, int limit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
