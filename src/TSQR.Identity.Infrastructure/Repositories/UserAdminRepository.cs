using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using TSQR.Identity.Infrastructure.Dapper;

namespace TSQR.Identity.Infrastructure.Repositories;

public sealed class UserAdminRepository(ISqlUnitOfWork uow) : IUserAdminRepository
{
    private const string ProfileColumns =
        "Id::text AS Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd, " +
        "CreatedBy, UpdatedBy, LockedBy, LockReason, DeletedAt, DeletedBy";

    public async Task<List<UserProfile>> GetAllAsync(CancellationToken ct = default)
    {
        var rows = await uow.Connection.QueryAsync<ProfileRow>(
            $"SELECT {ProfileColumns} FROM user_profiles " +
            "WHERE DeletedAt IS NULL ORDER BY CreatedAt DESC",
            ct: ct);
        return rows.Select(row => row.ToEntity()).ToList();
    }

    public async Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<ProfileRow>(
            $"SELECT {ProfileColumns} FROM user_profiles " +
            "WHERE Id = @Id::uuid AND DeletedAt IS NULL",
            new { Id = userId },
            ct);
        return row?.ToEntity();
    }

    public async Task UpdateAsync(UserProfile user, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"UPDATE user_profiles SET FirstName = @FirstName, LastName = @LastName,
              LockoutEnd = @LockoutEnd, UpdatedAt = @UpdatedAt,
              UpdatedBy = @UpdatedBy, LockedBy = @LockedBy, LockReason = @LockReason
              WHERE Id = @Id::uuid AND DeletedAt IS NULL",
            new
            {
                Id = user.Id.Value,
                user.FirstName,
                user.LastName,
                user.LockoutEnd,
                user.UpdatedAt,
                user.UpdatedBy,
                user.LockedBy,
                user.LockReason,
            },
            ct);
    }

    public async Task DeleteAsync(
        string userId,
        string? deletedBy = null,
        CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"UPDATE user_profiles
                 SET DeletedAt = now(),
                     DeletedBy = @DeletedBy,
                     UpdatedAt = now()
               WHERE Id = @Id::uuid AND DeletedAt IS NULL",
            new { Id = userId, DeletedBy = deletedBy },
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
        string? DeletedBy)
    {
        public UserProfile ToEntity() => UserProfile.Rehydrate(
            Id, FirstName, LastName, AvatarUrl, Bio, CreatedAt, UpdatedAt, LockoutEnd,
            LockedBy, LockReason, CreatedBy, UpdatedBy, DeletedAt, DeletedBy);
    }
}
