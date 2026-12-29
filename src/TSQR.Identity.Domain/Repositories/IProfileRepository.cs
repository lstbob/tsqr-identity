using TSQR.Identity.Domain.Entities;

namespace TSQR.Identity.Domain.Repositories;

public interface IProfileRepository
{
    Task<UserProfile?> GetByIdAsync(string userId, CancellationToken ct = default);
    Task<bool> ExistsAsync(string userId, CancellationToken ct = default);
    Task<bool> IsDeletedAsync(string userId, CancellationToken ct = default);
    Task<string?> FindEmailHolderAsync(string email, string exceptUserId, CancellationToken ct = default);
    Task<bool> CreateAsync(UserProfile profile, CancellationToken ct = default);
    Task<bool> TryRegisterAsync(UserProfile profile, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetExpiredRegistrationIdsAsync(DateTime cutoff, int limit, CancellationToken ct = default);
    Task<bool> DeleteExpiredRegistrationAsync(UserProfile profile, CancellationToken ct = default);
    Task<bool> ConfirmAccountAsync(UserProfile profile, CancellationToken ct = default);
    Task<Result> SaveEmailAsync(UserProfile profile, CancellationToken ct = default);
    Task<Result> SaveProfileAsync(UserProfile profile, CancellationToken ct = default);
    Task UpsertAsync(UserProfile profile, CancellationToken ct = default);
    Task UpdateAsync(UserProfile profile, CancellationToken ct = default);
}
