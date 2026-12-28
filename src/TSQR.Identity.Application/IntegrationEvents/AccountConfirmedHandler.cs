using Microsoft.Extensions.Logging;
using TSQR.Common.Messaging;

namespace TSQR.Identity.Application.IntegrationEvents;

public sealed class AccountConfirmedHandler(
    IProfileRepository profiles,
    ILogger<AccountConfirmedHandler> logger) : IIntegrationEventHandler<AccountConfirmed>
{
    private const string Actor = "tsqr-autheo";

    public async Task HandleAsync(AccountConfirmed integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty)
        {
            logger.LogWarning("Skipping AccountConfirmed {EventId} without a user id.", integrationEvent.EventId);
            return;
        }

        var userId = integrationEvent.UserId.ToString();
        var stored = await profiles.GetByIdAsync(userId, cancellationToken);
        if (stored is null && await profiles.IsDeletedAsync(userId, cancellationToken))
        {
            logger.LogInformation("Skipping AccountConfirmed for the deleted user {UserId}.", userId);
            return;
        }

        var profile = stored ?? NewProfile(userId);
        var email = profile.HasConfirmedEmail
            ? null
            : await FreeEmailAsync(integrationEvent.Email, userId, cancellationToken);
        var changed = profile.ConfirmAccount(email, integrationEvent.FullName, Actor);

        var saved = stored is null
            ? await profiles.CreateAsync(profile, cancellationToken)
            : !changed || await profiles.ConfirmAccountAsync(profile, cancellationToken);
        if (!saved)
            throw new InvalidOperationException($"The profile of user {userId} changed while AccountConfirmed was handled.");
    }

    private static UserProfile NewProfile(string userId)
    {
        var result = UserProfile.Create(userId, createdBy: Actor);
        return result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"The profile of user {userId} cannot be created.");
    }

    private async Task<Email?> FreeEmailAsync(string? value, string userId, CancellationToken cancellationToken)
    {
        var email = Email.Create(value);
        if (email.IsFailure)
        {
            logger.LogWarning("AccountConfirmed for user {UserId} has no valid email.", userId);
            return null;
        }

        var holder = await profiles.FindEmailHolderAsync(email.Value.Value, userId, cancellationToken);
        if (holder is null)
            return email.Value;

        logger.LogWarning(
            "The confirmed email of user {UserId} belongs to user {HolderId}. The profile is stored without it.",
            userId,
            holder);
        return null;
    }
}
