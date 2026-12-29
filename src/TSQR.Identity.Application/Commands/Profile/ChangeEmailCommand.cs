using Microsoft.Extensions.Logging;
using TSQR.Common.Messaging;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Application.Security;

namespace TSQR.Identity.Application.Commands.Profile;

public record ChangeEmailCommand(
    string UserId,
    string NewEmail,
    string Token);

public class ChangeEmailCommandHandler(
    IPendingEmailChangeRepository pendingChanges,
    IProfileRepository profiles,
    ICrossDomainEventBus bus,
    IEmailSender emailSender,
    IUnitOfWork uow,
    ILogger<ChangeEmailCommandHandler> logger) : IInteractor<ChangeEmailCommand, Result>
{
    public async Task<Result> ExecuteAsync(ChangeEmailCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.UserId))
            return new ValidationError("UserId", "A user id is required.");

        var emailResult = Email.Create(command.NewEmail, "NewEmail");
        if (emailResult.IsFailure)
            return emailResult.Error;

        var newEmail = emailResult.Value.Value;

        if (string.IsNullOrWhiteSpace(command.Token))
            return InvalidToken();

        var pending = await pendingChanges.GetByTokenHashAsync(
            EmailChangeToken.Hash(command.Token), ct);

        if (pending is null)
            return InvalidToken();

        if (!string.Equals(pending.UserId, command.UserId, StringComparison.Ordinal))
            return InvalidToken();

        if (!string.Equals(pending.NewEmail, newEmail, StringComparison.Ordinal))
            return InvalidToken();

        if (pending.IsConfirmed)
            return new ValidationError("Token", "This email change has already been confirmed.");

        if (pending.IsExpired(DateTime.UtcNow))
            return new ValidationError("Token", "This email change request has expired.");

        var profile = await profiles.GetByIdAsync(command.UserId, ct);
        if (profile is null)
            return new NotFoundError("UserId", "Profile not found.");

        if (await profiles.FindEmailHolderAsync(pending.NewEmail, command.UserId, ct) is not null)
            return new ValidationError("NewEmail", "This email is already in use.");

        var oldEmail = profile.Email;

        var confirmResult = pending.Confirm(oldEmail);
        if (confirmResult.IsFailure)
            return confirmResult;

        var changeResult = profile.ChangeEmail(emailResult.Value, command.UserId);
        if (changeResult.IsFailure)
            return changeResult;

        var saved = await profiles.SaveEmailAsync(profile, ct);
        if (saved.IsFailure)
            return saved;

        if (!await pendingChanges.UpdateAsync(pending, ct))
            return new ConflictError("PendingEmailChange", "The email change was already confirmed.");

        await bus.PublishAsync(
            new UserEmailChanged(Guid.Parse(command.UserId), profile.Email!, profile.EmailVersion), ct);
        await uow.SaveChangesAsync(ct);

        if (oldEmail is not null)
        {
            try
            {
                await emailSender.SendEmailChangedNoticeAsync(oldEmail, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("The email changed notice for user {UserId} could not be sent.", command.UserId);
            }
        }

        return Result.Success();
    }

    private static ValidationError InvalidToken() =>
        new("Token", "The email-change token is invalid or has expired.");
}
