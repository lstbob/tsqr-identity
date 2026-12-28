using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;
using TSQR.Identity.Infrastructure.Dapper;

namespace TSQR.Identity.Infrastructure.Repositories;

public sealed class PendingEmailChangeRepository(ISqlUnitOfWork uow) : IPendingEmailChangeRepository
{
    public async Task AddAsync(PendingEmailChange change, CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            @"INSERT INTO pending_email_changes
                  (Id, UserId, NewEmail, TokenHash, ExpiresAt, CreatedAt, IsConfirmed, PreviousEmail)
              VALUES
                  (@Id, @UserId::uuid, @NewEmail, @TokenHash, @ExpiresAt, @CreatedAt, @IsConfirmed, @PreviousEmail)",
            new
            {
                change.Id,
                change.UserId,
                change.NewEmail,
                change.TokenHash,
                change.ExpiresAt,
                change.CreatedAt,
                change.IsConfirmed,
                change.PreviousEmail,
            }, ct);
    }

    public async Task<PendingEmailChange?> GetByTokenHashAsync(
        string tokenHash,
        CancellationToken ct = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<PendingEmailChangeRow>(
            @"SELECT Id, UserId::text AS UserId, NewEmail, TokenHash, ExpiresAt, CreatedAt, IsConfirmed, PreviousEmail
              FROM pending_email_changes
              WHERE TokenHash = @TokenHash",
            new { TokenHash = tokenHash },
            ct);

        return row?.ToEntity();
    }

    public async Task<PendingEmailChange?> GetLatestConfirmedAsync(
        string userId,
        string email,
        CancellationToken ct = default)
    {
        var row = await uow.Connection.QuerySingleOrDefaultAsync<PendingEmailChangeRow>(
            @"SELECT Id, UserId::text AS UserId, NewEmail, TokenHash, ExpiresAt, CreatedAt, IsConfirmed, PreviousEmail
              FROM pending_email_changes
              WHERE UserId = @UserId::uuid AND IsConfirmed = TRUE
                AND lower(btrim(NewEmail)) = lower(btrim(@Email))
              ORDER BY CreatedAt DESC
              LIMIT 1",
            new { UserId = userId, Email = email },
            ct);

        return row?.ToEntity();
    }

    public async Task DeleteUnconfirmedForUserAsync(
        string userId,
        CancellationToken ct = default)
    {
        await uow.Connection.ExecuteAsync(
            "DELETE FROM pending_email_changes WHERE UserId = @UserId::uuid AND IsConfirmed = FALSE",
            new { UserId = userId },
            ct);
    }

    public async Task<bool> UpdateAsync(PendingEmailChange change, CancellationToken ct = default)
    {
        var affected = await uow.Connection.ExecuteAsync(
            @"UPDATE pending_email_changes SET IsConfirmed = @IsConfirmed, PreviousEmail = @PreviousEmail
              WHERE Id = @Id AND IsConfirmed = FALSE",
            new { change.Id, change.IsConfirmed, change.PreviousEmail },
            ct);
        return affected == 1;
    }

    private sealed record PendingEmailChangeRow(
        string Id,
        string UserId,
        string NewEmail,
        string TokenHash,
        DateTime ExpiresAt,
        DateTime CreatedAt,
        bool IsConfirmed,
        string? PreviousEmail)
    {
        public PendingEmailChange ToEntity() =>
            PendingEmailChange.Rehydrate(
                Id, UserId, NewEmail, TokenHash, ExpiresAt, CreatedAt, IsConfirmed, PreviousEmail);
    }
}
