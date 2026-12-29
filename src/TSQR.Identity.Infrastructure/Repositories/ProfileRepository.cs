using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using TSQR.Identity.Infrastructure.Dapper;

namespace TSQR.Identity.Infrastructure.Repositories;

public sealed class ProfileRepository(ISqlUnitOfWork uow) : IProfileRepository
{
    private const string ProfileColumns =
        "Id::text AS Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd, " +
        "CreatedBy, UpdatedBy, LockedBy, LockReason, DeletedAt, DeletedBy, " +
        "Email, EmailVersion, NameVersion, xmin::text::bigint AS RowVersion";

    public async Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<ProfileRow>(
            $"SELECT {ProfileColumns} FROM user_profiles WHERE Id = @Id::uuid AND DeletedAt IS NULL",
            new { Id = userId },
            ct);
        return row?.ToEntity();
    }

    public async Task<bool> ExistsAsync(string userId, CancellationToken ct = default)
    {
        var count = await uow.Connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM user_profiles WHERE Id = @Id::uuid AND DeletedAt IS NULL",
            new { Id = userId },
            ct);
        return count > 0;
    }

    public Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default) =>
        uow.Connection.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM user_profiles WHERE Id = @Id::uuid AND DeletedAt IS NOT NULL)",
            new { Id = userId },
            ct);

    public Task<string?> FindEmailHolderAsync(
        string email, string exceptUserId, CancellationToken ct = default) =>
        uow.Connection.QuerySingleOrDefaultAsync<string>(
            "SELECT Id::text FROM user_profiles " +
            "WHERE lower(btrim(Email)) = lower(btrim(@Email)) AND Id <> @ExceptId::uuid",
            new { Email = email, ExceptId = exceptUserId },
            ct);

    public async Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"INSERT INTO user_profiles
                  (Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd,
                   CreatedBy, UpdatedBy, LockedBy, LockReason, Email, EmailVersion, NameVersion)
              VALUES
                  (@Id::uuid, @FirstName, @LastName, @AvatarUrl, @Bio, @CreatedAt, @UpdatedAt, @LockoutEnd,
                   @CreatedBy, @UpdatedBy, @LockedBy, @LockReason, @Email, @EmailVersion, @NameVersion)
              ON CONFLICT (Id) DO NOTHING",
            new
            {
                Id = profile.Id.Value,
                profile.FirstName,
                profile.LastName,
                profile.AvatarUrl,
                profile.Bio,
                profile.CreatedAt,
                profile.UpdatedAt,
                profile.LockoutEnd,
                profile.CreatedBy,
                profile.UpdatedBy,
                profile.LockedBy,
                profile.LockReason,
                profile.Email,
                profile.EmailVersion,
                profile.NameVersion,
            },
            ct);
        return affected == 1;
    }

    public async Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"INSERT INTO user_profiles
                  (Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd,
                   CreatedBy, UpdatedBy, LockedBy, LockReason, Email, EmailVersion)
              VALUES
                  (@Id::uuid, @FirstName, @LastName, @AvatarUrl, @Bio, @CreatedAt, @UpdatedAt, @LockoutEnd,
                   @CreatedBy, @UpdatedBy, @LockedBy, @LockReason, @Email, @EmailVersion)
              ON CONFLICT DO NOTHING",
            new
            {
                Id = profile.Id.Value,
                profile.FirstName,
                profile.LastName,
                profile.AvatarUrl,
                profile.Bio,
                profile.CreatedAt,
                profile.UpdatedAt,
                profile.LockoutEnd,
                profile.CreatedBy,
                profile.UpdatedBy,
                profile.LockedBy,
                profile.LockReason,
                profile.Email,
                profile.EmailVersion,
            },
            ct);
        return affected == 1;
    }

    public async Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(
        DateTime cutoff, int limit, CancellationToken ct = default)
    {
        var ids = await uow.Connection.QueryAsync<string>(
            "SELECT Id::text FROM user_profiles " +
            "WHERE DeletedAt IS NULL AND Email IS NOT NULL AND EmailVersion = 0 AND CreatedAt < @Cutoff " +
            "ORDER BY CreatedAt LIMIT @Limit",
            new { Cutoff = cutoff, Limit = limit },
            ct);
        return ids.ToList();
    }

    public async Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"UPDATE user_profiles SET DeletedAt = @DeletedAt, DeletedBy = @DeletedBy,
              Email = NULL, FirstName = NULL, LastName = NULL,
              UpdatedAt = @UpdatedAt, UpdatedBy = @UpdatedBy
              WHERE Id = @Id::uuid AND DeletedAt IS NULL AND EmailVersion = 0
              AND xmin::text::bigint = @RowVersion",
            new
            {
                Id = profile.Id.Value,
                profile.DeletedAt,
                profile.DeletedBy,
                profile.UpdatedAt,
                profile.UpdatedBy,
                profile.RowVersion,
            },
            ct);
        return affected == 1;
    }

    public async Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"UPDATE user_profiles SET Email = @Email, EmailVersion = @EmailVersion,
              FirstName = @FirstName, LastName = @LastName,
              UpdatedAt = @UpdatedAt, UpdatedBy = @UpdatedBy
              WHERE Id = @Id::uuid AND DeletedAt IS NULL AND xmin::text::bigint = @RowVersion",
            new
            {
                Id = profile.Id.Value,
                profile.Email,
                profile.EmailVersion,
                profile.FirstName,
                profile.LastName,
                profile.UpdatedAt,
                profile.UpdatedBy,
                profile.RowVersion,
            },
            ct);
        return affected == 1;
    }

    public async Task<Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default)
    {
        try
        {
            var affected = await uow.Connection.ExecuteAsync(
                @"UPDATE user_profiles SET Email = @Email, EmailVersion = @EmailVersion,
                  UpdatedAt = @UpdatedAt, UpdatedBy = @UpdatedBy
                  WHERE Id = @Id::uuid AND DeletedAt IS NULL AND xmin::text::bigint = @RowVersion",
                new
                {
                    Id = profile.Id.Value,
                    profile.Email,
                    profile.EmailVersion,
                    profile.UpdatedAt,
                    profile.UpdatedBy,
                    profile.RowVersion,
                },
                ct);
            return affected == 1
                ? Result.Success()
                : new ConflictError("Profile", "The profile changed while the email was saved.");
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return new ValidationError("NewEmail", "This email is already in use.");
        }
    }

    public async Task<Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"UPDATE user_profiles SET FirstName = @FirstName, LastName = @LastName, Bio = @Bio,
              NameVersion = @NameVersion, UpdatedAt = @UpdatedAt, UpdatedBy = @UpdatedBy
              WHERE Id = @Id::uuid AND DeletedAt IS NULL AND xmin::text::bigint = @RowVersion",
            new
            {
                Id = profile.Id.Value,
                profile.FirstName,
                profile.LastName,
                profile.Bio,
                profile.NameVersion,
                profile.UpdatedAt,
                profile.UpdatedBy,
                profile.RowVersion,
            },
            ct);
        return affected == 1
            ? Result.Success()
            : new ConflictError("Profile", "The profile changed while it was saved.");
    }

    public async Task UpsertAsync(UserProfile profile, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO user_profiles
                  (Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd,
                   CreatedBy, UpdatedBy, LockedBy, LockReason)
              VALUES
                  (@Id::uuid, @FirstName, @LastName, @AvatarUrl, @Bio, @CreatedAt, @UpdatedAt, @LockoutEnd,
                   @CreatedBy, @UpdatedBy, @LockedBy, @LockReason)
              ON CONFLICT (Id) DO UPDATE SET
                  FirstName = COALESCE(EXCLUDED.FirstName, user_profiles.FirstName),
                  LastName = COALESCE(EXCLUDED.LastName, user_profiles.LastName),
                  AvatarUrl = COALESCE(EXCLUDED.AvatarUrl, user_profiles.AvatarUrl),
                  Bio = COALESCE(EXCLUDED.Bio, user_profiles.Bio),
                  UpdatedAt = EXCLUDED.UpdatedAt,
                  LockoutEnd = COALESCE(EXCLUDED.LockoutEnd, user_profiles.LockoutEnd),
                  CreatedBy = COALESCE(EXCLUDED.CreatedBy, user_profiles.CreatedBy),
                  UpdatedBy = COALESCE(EXCLUDED.UpdatedBy, user_profiles.UpdatedBy),
                  LockedBy = COALESCE(EXCLUDED.LockedBy, user_profiles.LockedBy),
                  LockReason = COALESCE(EXCLUDED.LockReason, user_profiles.LockReason)
              WHERE user_profiles.DeletedAt IS NULL",
            new
            {
                Id = profile.Id.Value,
                profile.FirstName,
                profile.LastName,
                profile.AvatarUrl,
                profile.Bio,
                profile.CreatedAt,
                profile.UpdatedAt,
                profile.LockoutEnd,
                profile.CreatedBy,
                profile.UpdatedBy,
                profile.LockedBy,
                profile.LockReason,
            },
            ct);
    }

    public async Task UpdateAsync(UserProfile profile, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"UPDATE user_profiles SET FirstName = @FirstName, LastName = @LastName,
              AvatarUrl = @AvatarUrl, Bio = @Bio, UpdatedAt = @UpdatedAt, LockoutEnd = @LockoutEnd,
              UpdatedBy = @UpdatedBy, LockedBy = @LockedBy, LockReason = @LockReason
              WHERE Id = @Id::uuid AND DeletedAt IS NULL",
            new
            {
                Id = profile.Id.Value,
                profile.FirstName,
                profile.LastName,
                profile.AvatarUrl,
                profile.Bio,
                profile.CreatedAt,
                profile.UpdatedAt,
                profile.LockoutEnd,
                profile.CreatedBy,
                profile.UpdatedBy,
                profile.LockedBy,
                profile.LockReason,
            },
            ct);
    }

    private sealed record ProfileRow(
        string Id,
        string? FirstName,
        string? LastName,
        string? AvatarUrl,
        string? Bio,
        DateTime CreatedAt,
        DateTime UpdatedAt,
        DateTime? LockoutEnd,
        string? CreatedBy,
        string? UpdatedBy,
        string? LockedBy,
        string? LockReason,
        DateTime? DeletedAt,
        string? DeletedBy,
        string? Email,
        int EmailVersion,
        int NameVersion,
        long RowVersion)
    {
        public UserProfile ToEntity()
        {
            var profile = UserProfile.Rehydrate(
                Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd,
                LockedBy, LockReason, CreatedBy, UpdatedBy, DeletedAt, DeletedBy,
                Email, EmailVersion, NameVersion);
            profile.SetRowVersion(RowVersion);
            return profile;
        }
    }
}
