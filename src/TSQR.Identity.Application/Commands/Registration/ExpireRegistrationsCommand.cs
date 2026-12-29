using Microsoft.Extensions.Logging;

namespace TSQR.Identity.Application.Commands.Registration;

public record ExpireRegistrationsCommand(int BatchSize = 100);

public class ExpireRegistrationsCommandHandler(
    IProfileRepository profiles,
    IUnitOfWork uow,
    TimeProvider timeProvider,
    ILogger<ExpireRegistrationsCommandHandler> logger) : IInteractor<ExpireRegistrationsCommand, Result<int>>
{
    private const string Actor = "tsqr-identity";

    public async Task<Result<int>> ExecuteAsync(ExpireRegistrationsCommand command, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var ids = await profiles.GetExpiredRegistrationIdsAsync(now - UserProfile.RegistrationLifetime, command.BatchSize, ct);

        var expired = 0;
        foreach (var id in ids)
        {
            var profile = await profiles.GetByIdAsync(id, ct);
            if (profile is null || profile.ExpireRegistration(now, Actor).IsFailure)
                continue;

            if (!await profiles.DeleteExpiredRegistrationAsync(profile, ct))
            {
                logger.LogWarning("The registration of user {UserId} changed while it expired.", id);
                continue;
            }

            await uow.SaveChangesAsync(ct);
            expired++;
            logger.LogInformation("The registration of user {UserId} expired.", id);
        }

        return expired;
    }
}
