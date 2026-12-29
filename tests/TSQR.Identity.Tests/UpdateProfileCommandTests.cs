using TSQR.Common.Errors;
using TSQR.Identity.Application.Commands.Profile;
using TSQR.Identity.Domain;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;

namespace TSQR.Identity.Tests;

public class UpdateProfileCommandTests
{
    [Fact]
    public async Task Execute_ReadsTheStoredProfileAndSavesTheChange()
    {
        var userId = Guid.NewGuid().ToString();
        var profiles = new RecordingProfileRepository
        {
            Stored = UserProfile.Rehydrate(
                userId, "Ada", "Lovelace", null, null, DateTime.UtcNow, DateTime.UtcNow,
                null, null, null, null, null, null, null),
        };
        var uow = new RecordingUnitOfWork();
        var handler = new UpdateProfileCommandHandler(
            profiles, new EmailChangeTests.FakeCrossDomainEventBus(), uow,
            new TestCurrentUser("profile-owner"),
            new EmailChangeTests.RecordingLogger<UpdateProfileCommandHandler>());

        var result = await handler.ExecuteAsync(
            new UpdateProfileCommand(userId, "Ada", "Lovelace", "Mathematician"));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, profiles.GetByIdCalls);
        Assert.Equal(1, profiles.SaveProfileCalls);
        Assert.Equal(1, uow.SaveCalls);
        Assert.Equal("Mathematician", profiles.Stored!.Bio);
        Assert.Equal("profile-owner", profiles.Stored.UpdatedBy);
    }

    [Fact]
    public async Task Execute_BlankUserId_ReturnsValidationErrorWithoutWriting()
    {
        var profiles = new RecordingProfileRepository();
        var uow = new RecordingUnitOfWork();
        var handler = new UpdateProfileCommandHandler(
            profiles, new EmailChangeTests.FakeCrossDomainEventBus(), uow, new TestCurrentUser(),
            new EmailChangeTests.RecordingLogger<UpdateProfileCommandHandler>());

        var result = await handler.ExecuteAsync(
            new UpdateProfileCommand(" ", "Ada", "Lovelace", null));

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(0, profiles.SaveProfileCalls);
        Assert.Equal(0, uow.SaveCalls);
    }

    private sealed class RecordingProfileRepository : IProfileRepository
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

        public int GetByIdCalls { get; private set; }
        public int UpsertCalls { get; private set; }
        public int SaveProfileCalls { get; private set; }
        public UserProfile? Stored { get; set; }

        public Task<TSQR.Common.Results.Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default)
        {
            SaveProfileCalls++;
            Stored = profile;
            return Task.FromResult(TSQR.Common.Results.Result.Success());
        }

        public Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
        {
            GetByIdCalls++;
            return Task.FromResult(Stored);
        }

        public Task<bool> ExistsAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<string?> FindEmailHolderAsync(
            string email, string exceptUserId, CancellationToken ct = default) =>
            Task.FromResult<string?>(null);

        public Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task UpsertAsync(UserProfile profile, CancellationToken ct = default)
        {
            UpsertCalls++;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(UserProfile profile, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class RecordingUnitOfWork : IUnitOfWork
    {
        public int SaveCalls { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            return Task.FromResult(0);
        }
    }
}
