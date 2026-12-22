using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.Security;

namespace TSQR.Identity.Application.Commands.Profile;

public record ChangeEmailCommand(
    string UserId,
    string NewEmail,
    string Token,
    string AccessToken);

public class ChangeEmailCommandHandler(
    IPendingEmailChangeRepository pendingChanges,
    IAutheoEmailClient autheo,
    IUnitOfWork uow) : IInteractor<ChangeEmailCommand, Result>
{
    public async Task<Result> ExecuteAsync(ChangeEmailCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.UserId))
            return new ValidationError("UserId", "A user id is required.");

        if (string.IsNullOrWhiteSpace(command.AccessToken))
            return new ValidationError("AccessToken", "Authentication is required.");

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

        // autheo owns Users.Email. The client exchanges the identity-scoped
        // token for an autheo-scoped one before calling autheo, preserving the
        // caller's subject and claims across the service boundary.
        var update = await autheo.ChangeEmailAsync(command.AccessToken, pending.NewEmail, ct);
        if (update.IsFailure)
            return update;

        var confirmResult = pending.Confirm();
        if (confirmResult.IsFailure)
            return confirmResult;

        await pendingChanges.UpdateAsync(pending, ct);
        await uow.SaveChangesAsync(ct);

        return Result.Success();
    }

    private static ValidationError InvalidToken() =>
        new("Token", "The email-change token is invalid or has expired.");
}
