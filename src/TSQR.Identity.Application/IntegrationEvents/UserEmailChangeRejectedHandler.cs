using Microsoft.Extensions.Logging;
using TSQR.Common.Messaging;
using TSQR.Identity.Application.Abstractions;

namespace TSQR.Identity.Application.IntegrationEvents;

public sealed class UserEmailChangeRejectedHandler(
    IProfileRepository profiles,
    IPendingEmailChangeRepository pendingChanges,
    IEmailSender emailSender,
    ILogger<UserEmailChangeRejectedHandler> logger) : IIntegrationEventHandler<UserEmailChangeRejected>
{
    private const string Actor = "tsqr-autheo";

    public async Task HandleAsync(UserEmailChangeRejected integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.UserId == Guid.Empty)
        {
            logger.LogWarning("Skipping UserEmailChangeRejected {EventId} without a user id.", integrationEvent.EventId);
            return;
        }

        var userId = integrationEvent.UserId.ToString();
        var profile = await profiles.GetByIdAsync(userId, cancellationToken);
        if (profile is null)
        {
            logger.LogInformation("Skipping UserEmailChangeRejected for the missing or deleted user {UserId}.", userId);
            return;
        }

        if (!profile.IsCurrentEmail(integrationEvent.RejectedEmail, integrationEvent.EmailVersion))
        {
            logger.LogInformation("Ignoring a stale UserEmailChangeRejected for user {UserId}.", userId);
            return;
        }

        var rejectedEmail = Email.Create(integrationEvent.RejectedEmail).Value.Value;
        var confirmed = await pendingChanges.GetLatestConfirmedAsync(userId, rejectedEmail, cancellationToken);
        if (confirmed is null)
        {
            logger.LogWarning("Skipping UserEmailChangeRejected for user {UserId}: no confirmed email change found.", userId);
            return;
        }

        var previousEmail = confirmed.PreviousEmail;
        if (previousEmail is not null
            && await profiles.FindEmailHolderAsync(previousEmail, userId, cancellationToken) is not null)
        {
            logger.LogWarning(
                "The previous email of user {UserId} belongs to another profile. The email is not restored; review is needed.",
                userId);
            return;
        }

        var restored = profile.RestoreEmail(rejectedEmail, integrationEvent.EmailVersion, previousEmail, Actor);
        if (restored.IsFailure)
            return;

        var saved = await profiles.SaveEmailAsync(profile, cancellationToken);
        if (saved.IsFailure)
            throw new InvalidOperationException(
                $"The profile of user {userId} could not be saved while UserEmailChangeRejected was handled: {saved.Error.Code}.");

        var recipient = previousEmail ?? integrationEvent.RejectedEmail;
        try
        {
            await emailSender.SendEmailChangeRejectedNoticeAsync(recipient, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("The email change rejected notice for user {UserId} could not be sent.", userId);
        }
    }
}
