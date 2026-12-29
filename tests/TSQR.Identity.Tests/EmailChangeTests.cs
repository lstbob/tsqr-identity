using Microsoft.Extensions.Logging;
using TSQR.Common.Errors;
using TSQR.Common.Messaging;
using TSQR.Common.Results;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.Commands.Profile;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Application.Security;
using TSQR.Identity.Domain;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;

namespace TSQR.Identity.Tests;

public class EmailChangeTests
{
    [Fact]
    public async Task RequestEmailChange_PersistsHashedTokenAndDispatchesRawToken()
    {
        var pendingRepo = new FakePendingEmailChangeRepository();
        var profiles = new FakeProfileRepository();
        var email = new FakeEmailSender();
        var uow = new FakeUnitOfWork();
        var handler = new RequestEmailChangeCommandHandler(pendingRepo, profiles, email, uow);

        var result = await handler.ExecuteAsync(
            new RequestEmailChangeCommand("user-1", " New@Example.COM "));

        Assert.True(result.IsSuccess);
        var pending = Assert.Single(pendingRepo.Items);
        Assert.Equal("new@example.com", pending.NewEmail);
        Assert.Equal("user-1", pending.UserId);
        Assert.NotNull(email.Token);
        Assert.NotEqual(email.Token, pending.TokenHash);
        Assert.Equal(EmailChangeToken.Hash(email.Token!), pending.TokenHash);
        Assert.True(pending.ExpiresAt > DateTime.UtcNow);
        Assert.False(pending.IsConfirmed);
        Assert.NotNull(profiles.Created);
        Assert.Equal(1, uow.SaveCount);
    }

    [Fact]
    public async Task RequestEmailChange_ReplacesEarlierUnconfirmedRequest()
    {
        var pendingRepo = new FakePendingEmailChangeRepository();
        var old = PendingEmailChange.Create(
            "user-1",
            "old@example.com",
            EmailChangeToken.Hash("old-token"),
            DateTime.UtcNow.AddHours(2)).Value;
        pendingRepo.Items.Add(old);

        var handler = new RequestEmailChangeCommandHandler(
            pendingRepo,
            new FakeProfileRepository { Exists = true },
            new FakeEmailSender(),
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new RequestEmailChangeCommand("user-1", "new@example.com"));

        Assert.True(result.IsSuccess);
        var pending = Assert.Single(pendingRepo.Items);
        Assert.NotEqual(old.Id, pending.Id);
        Assert.Equal("new@example.com", pending.NewEmail);
    }

    [Fact]
    public async Task RequestEmailChange_InvalidEmail_ReturnsValidationError()
    {
        var pendingRepo = new FakePendingEmailChangeRepository();
        var email = new FakeEmailSender();
        var handler = new RequestEmailChangeCommandHandler(
            pendingRepo,
            new FakeProfileRepository(),
            email,
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new RequestEmailChangeCommand("user-1", "not-an-email"));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Empty(pendingRepo.Items);
        Assert.Null(email.Token);
    }

    [Fact]
    public async Task RequestEmailChange_EmailDeliveryFailure_ReturnsError()
    {
        var pendingRepo = new FakePendingEmailChangeRepository();
        var handler = new RequestEmailChangeCommandHandler(
            pendingRepo,
            new FakeProfileRepository(),
            new FakeEmailSender { ThrowOnSend = true },
            new FakeUnitOfWork());

        var result = await handler.ExecuteAsync(
            new RequestEmailChangeCommand("user-1", "new@example.com"));

        Assert.True(result.IsFailure);
        Assert.Equal("EmailDeliveryFailed", result.Error.Code);
        Assert.Single(pendingRepo.Items);
    }

    [Fact]
    public async Task ChangeEmail_ValidToken_StoresEmailAndPublishesOneEventBeforeTheCommit()
    {
        var f = new ConfirmFixture();

        var result = await f.ConfirmAsync();

        Assert.True(result.IsSuccess);
        Assert.True(f.Pending.IsConfirmed);
        Assert.Equal("old@example.org", f.Pending.PreviousEmail);
        Assert.Equal("new@example.com", f.Profile.Email);
        Assert.Equal(2, f.Profile.EmailVersion);
        var published = Assert.IsType<UserEmailChanged>(Assert.Single(f.Bus.Published));
        Assert.Equal(f.UserGuid, published.UserId);
        Assert.Equal("new@example.com", published.NewEmail);
        Assert.Equal(2, published.EmailVersion);
        Assert.Equal(["saveEmail", "updatePending", "publish", "commit", "notice"], f.Journal);
    }

    [Fact]
    public async Task ChangeEmail_ValidToken_SendsTheNoticeToTheOldAddressAfterTheCommit()
    {
        var f = new ConfirmFixture();

        await f.ConfirmAsync();

        Assert.Equal("old@example.org", Assert.Single(f.Sender.ChangedNotices));
        Assert.Equal("commit", f.Journal[^2]);
        Assert.Equal("notice", f.Journal[^1]);
    }

    [Fact]
    public async Task ChangeEmail_ProfileWithoutEmail_SendsNoNotice()
    {
        var f = new ConfirmFixture(oldEmail: null, version: 0);

        var result = await f.ConfirmAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(f.Sender.ChangedNotices);
        Assert.Null(f.Pending.PreviousEmail);
        Assert.Equal(1, f.Profile.EmailVersion);
        Assert.Equal(1, Assert.IsType<UserEmailChanged>(Assert.Single(f.Bus.Published)).EmailVersion);
    }

    [Fact]
    public async Task ChangeEmail_FailedNotice_StillSucceeds()
    {
        var f = new ConfirmFixture();
        f.Sender.ThrowOnNotice = true;

        var result = await f.ConfirmAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", f.Profile.Email);
        Assert.Single(f.Bus.Published);
    }

    [Fact]
    public async Task ChangeEmail_EmailHeldByAnotherUser_ReturnsValidationErrorAndPublishesNothing()
    {
        var f = new ConfirmFixture();
        f.Profiles.EmailHolder = Guid.NewGuid().ToString();

        var result = await f.ConfirmAsync();

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.False(f.Pending.IsConfirmed);
        Assert.Empty(f.Bus.Published);
        Assert.Equal("old@example.org", f.Profile.Email);
        Assert.Equal(1, f.Profile.EmailVersion);
        Assert.Equal(0, f.Uow.SaveCount);
    }

    [Fact]
    public async Task ChangeEmail_SaveConflict_ReturnsConflictErrorAndPublishesNothing()
    {
        var f = new ConfirmFixture();
        f.Profiles.SaveEmailResult = Result.Failure(new ConflictError("Profile", "The profile changed."));

        var result = await f.ConfirmAsync();

        Assert.True(result.IsFailure);
        Assert.IsType<ConflictError>(result.Error);
        Assert.Empty(f.Bus.Published);
        Assert.Equal(0, f.Uow.SaveCount);
    }

    [Fact]
    public async Task ChangeEmail_PendingChangeAlreadyUpdated_ReturnsConflictErrorAndPublishesNothing()
    {
        var f = new ConfirmFixture();
        f.PendingRepo.UpdateResult = false;

        var result = await f.ConfirmAsync();

        Assert.IsType<ConflictError>(result.Error);
        Assert.Empty(f.Bus.Published);
        Assert.Equal(0, f.Uow.SaveCount);
    }

    [Fact]
    public async Task ChangeEmail_ExpiredToken_PublishesNothing()
    {
        var f = new ConfirmFixture(expired: true);

        var result = await f.ConfirmAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("Token", result.Error.Code);
        Assert.False(f.Pending.IsConfirmed);
        Assert.Empty(f.Bus.Published);
        Assert.Equal("old@example.org", f.Profile.Email);
    }

    [Fact]
    public async Task ChangeEmail_WrongUser_RejectsToken()
    {
        var f = new ConfirmFixture();

        var result = await f.Handler.ExecuteAsync(new ChangeEmailCommand(
            Guid.NewGuid().ToString(), "new@example.com", f.Token));

        Assert.True(result.IsFailure);
        Assert.Empty(f.Bus.Published);
    }

    [Fact]
    public async Task ChangeEmail_WrongEmail_RejectsToken()
    {
        var f = new ConfirmFixture();

        var result = await f.Handler.ExecuteAsync(new ChangeEmailCommand(
            f.UserId, "different@example.com", f.Token));

        Assert.True(result.IsFailure);
        Assert.Empty(f.Bus.Published);
    }

    [Fact]
    public async Task ChangeEmail_AlreadyConfirmed_RejectsReplayAndPublishesNothing()
    {
        var f = new ConfirmFixture();
        Assert.True(f.Pending.Confirm("old@example.org").IsSuccess);

        var result = await f.ConfirmAsync();

        Assert.True(result.IsFailure);
        Assert.Empty(f.Bus.Published);
    }

    [Fact]
    public void EmailChangeToken_GenerateIsUrlSafeAndHashIsStable()
    {
        var token = EmailChangeToken.Generate();
        var hash = EmailChangeToken.Hash(token);

        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
        Assert.DoesNotContain('=', token);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, EmailChangeToken.Hash(token));
        Assert.NotEqual(hash, EmailChangeToken.Hash(EmailChangeToken.Generate()));
    }

    [Fact]
    public void Rehydrate_RestoresAllFieldsIncludingExpiredEntryWithoutValidating()
    {
        var created = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var expires = created.AddHours(1);

        var pending = PendingEmailChange.Rehydrate(
            "pending-1", "user-1", "not-an-email", "hash", expires, created, true,
            previousEmail: "prev@example.org");

        Assert.Equal("pending-1", pending.Id);
        Assert.Equal("user-1", pending.UserId);
        Assert.Equal("not-an-email", pending.NewEmail);
        Assert.Equal("hash", pending.TokenHash);
        Assert.Equal(expires, pending.ExpiresAt);
        Assert.Equal(created, pending.CreatedAt);
        Assert.True(pending.IsConfirmed);
        Assert.Equal("prev@example.org", pending.PreviousEmail);
        Assert.True(pending.IsExpired(DateTime.UtcNow));
    }

    internal static PendingEmailChange AddPending(
        FakePendingEmailChangeRepository repo,
        string token,
        string userId = "user-1",
        string email = "new@example.com",
        DateTime? expiresAt = null,
        DateTime? createdAt = null)
    {
        var now = createdAt ?? DateTime.UtcNow;
        var pending = PendingEmailChange.Create(
            userId,
            email,
            EmailChangeToken.Hash(token),
            expiresAt ?? DateTime.UtcNow.AddHours(1),
            now).Value;
        repo.Items.Add(pending);
        return pending;
    }

    internal sealed class ConfirmFixture
    {
        public List<string> Journal { get; } = [];
        public string UserId { get; } = Guid.NewGuid().ToString();
        public string NewEmail { get; }
        public Guid UserGuid => Guid.Parse(UserId);
        public string Token { get; } = EmailChangeToken.Generate();
        public FakePendingEmailChangeRepository PendingRepo { get; }
        public FakeProfileRepository Profiles { get; }
        public FakeCrossDomainEventBus Bus { get; }
        public FakeEmailSender Sender { get; }
        public FakeUnitOfWork Uow { get; }
        public RecordingLogger<ChangeEmailCommandHandler> Logger { get; } = new();
        public PendingEmailChange Pending { get; }
        public UserProfile Profile => Profiles.Created!;
        public ChangeEmailCommandHandler Handler { get; }

        public ConfirmFixture(string? oldEmail = "old@example.org", int version = 1, bool expired = false, string newEmail = "new@example.com")
        {
            NewEmail = newEmail;
            PendingRepo = new FakePendingEmailChangeRepository { Journal = Journal };
            Profiles = new FakeProfileRepository { Journal = Journal };
            Bus = new FakeCrossDomainEventBus { Journal = Journal };
            Sender = new FakeEmailSender { Journal = Journal };
            Uow = new FakeUnitOfWork { Journal = Journal };
            Profiles.Seed(UserProfile.Rehydrate(
                UserId, "Ada", "Lovelace", null, null, DateTime.UtcNow, DateTime.UtcNow,
                null, null, null, null, null, null, null, oldEmail, version));
            Pending = AddPending(
                PendingRepo,
                Token,
                UserId,
                newEmail,
                expired ? DateTime.UtcNow.AddMinutes(-1) : null,
                expired ? DateTime.UtcNow.AddHours(-2) : null);
            Handler = new ChangeEmailCommandHandler(PendingRepo, Profiles, Bus, Sender, Uow, Logger);
        }

        public Task<Result> ConfirmAsync() =>
            Handler.ExecuteAsync(new ChangeEmailCommand(UserId, NewEmail, Token));
    }

    internal sealed class FakeCrossDomainEventBus : ICrossDomainEventBus
    {
        public List<string> Journal { get; init; } = [];
        public List<object> Published { get; } = [];

        public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : class, IIntegrationEvent
        {
            Journal.Add("publish");
            Published.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    internal sealed class FakePendingEmailChangeRepository : IPendingEmailChangeRepository
    {
        public List<string> Journal { get; init; } = [];
        public List<PendingEmailChange> Items { get; } = [];
        public bool UpdateResult { get; set; } = true;

        public Task AddAsync(PendingEmailChange change, CancellationToken ct = default)
        {
            Items.Add(change);
            return Task.CompletedTask;
        }

        public Task<PendingEmailChange?> GetByTokenHashAsync(
            string tokenHash,
            CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.TokenHash == tokenHash));

        public Task<PendingEmailChange?> GetLatestConfirmedAsync(
            string userId,
            string email,
            CancellationToken ct = default) =>
            Task.FromResult(Items.LastOrDefault(x =>
                x.UserId == userId && x.IsConfirmed && x.NewEmail == email));

        public Task DeleteUnconfirmedForUserAsync(
            string userId,
            CancellationToken ct = default)
        {
            Items.RemoveAll(x => x.UserId == userId && !x.IsConfirmed);
            return Task.CompletedTask;
        }

        public Task<bool> UpdateAsync(PendingEmailChange change, CancellationToken ct = default)
        {
            Journal.Add("updatePending");
            return Task.FromResult(UpdateResult);
        }
    }

    internal sealed class FakeProfileRepository : IProfileRepository
    {
        public Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(
            DateTime cutoff, int limit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public List<string> Journal { get; init; } = [];
        public bool Exists { get; set; }
        public UserProfile? Created { get; private set; }
        public string? EmailHolder { get; set; }
        public bool Deleted { get; set; }
        public Result SaveEmailResult { get; set; } = Result.Success();
        public int SaveEmailCount { get; private set; }

        public void Seed(UserProfile profile)
        {
            Created = profile;
            Exists = true;
        }

        public Task<UserProfile?> GetByIdAsync(
            string userId,
            CancellationToken ct = default) =>
            Task.FromResult(Deleted ? null : Created);

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Exists);

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Deleted);

        public Task<string?> FindEmailHolderAsync(
            string email, string exceptUserId, CancellationToken ct = default) =>
            Task.FromResult(EmailHolder);

        public Task<Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default)
        {
            Journal.Add("saveEmail");
            SaveEmailCount++;
            return Task.FromResult(SaveEmailResult);
        }

        public Task<Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default) =>
            Task.FromResult(Result.Success());

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default)
        {
            Created = profile;
            Exists = true;
            return Task.FromResult(true);
        }

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default)
        {
            Created = profile;
            Exists = true;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    internal sealed class FakeEmailSender : IEmailSender
    {
        public List<string> AccountExistsNotices { get; } = [];
        public bool CancelOnNotice { get; set; }

        public Task SendAccountExistsNoticeAsync(string toEmail, CancellationToken ct = default)
        {
            if (CancelOnNotice)
                throw new OperationCanceledException();
            if (ThrowOnNotice)
                throw new InvalidOperationException("SMTP is down.");
            Journal.Add("accountExistsNotice");
            AccountExistsNotices.Add(toEmail);
            return Task.CompletedTask;
        }

        public List<string> Journal { get; init; } = [];
        public string? Token { get; private set; }
        public string? NewEmail { get; private set; }
        public DateTime ExpiresAt { get; private set; }
        public bool ThrowOnSend { get; init; }
        public bool ThrowOnNotice { get; set; }
        public List<string> ChangedNotices { get; } = [];
        public List<string> RejectedNotices { get; } = [];

        public Task SendEmailChangeConfirmationAsync(
            string newEmail,
            string token,
            DateTime expiresAt,
            CancellationToken ct = default)
        {
            if (ThrowOnSend)
                throw new InvalidOperationException("SMTP is not configured.");

            NewEmail = newEmail;
            Token = token;
            ExpiresAt = expiresAt;
            return Task.CompletedTask;
        }

        public Task SendEmailChangedNoticeAsync(string oldEmail, CancellationToken ct = default)
        {
            if (ThrowOnNotice)
                throw new InvalidOperationException("SMTP is down.");
            Journal.Add("notice");
            ChangedNotices.Add(oldEmail);
            return Task.CompletedTask;
        }

        public Task SendEmailChangeRejectedNoticeAsync(string toEmail, CancellationToken ct = default)
        {
            if (ThrowOnNotice)
                throw new InvalidOperationException("SMTP is down.");
            Journal.Add("rejectedNotice");
            RejectedNotices.Add(toEmail);
            return Task.CompletedTask;
        }
    }

    internal sealed class FakeUnitOfWork : IUnitOfWork
    {
        public List<string> Journal { get; init; } = [];
        public int SaveCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            Journal.Add("commit");
            return Task.FromResult(0);
        }
    }

    internal sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            Entries.Add((logLevel, exception is null ? text : text + " " + exception));
        }
    }
}
