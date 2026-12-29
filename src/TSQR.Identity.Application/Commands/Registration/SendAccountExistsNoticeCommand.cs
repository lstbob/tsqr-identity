using Microsoft.Extensions.Logging;
using TSQR.Identity.Application.Abstractions;

namespace TSQR.Identity.Application.Commands.Registration;

public record SendAccountExistsNoticeCommand(string HolderId, string Email);

public class SendAccountExistsNoticeCommandHandler(
    IProfileRepository profiles,
    IEmailSender emailSender,
    ILogger<SendAccountExistsNoticeCommandHandler> logger) : IInteractor<SendAccountExistsNoticeCommand, Result>
{
    public async Task<Result> ExecuteAsync(SendAccountExistsNoticeCommand command, CancellationToken ct = default)
    {
        var holder = await profiles.GetByIdAsync(command.HolderId, ct);
        if (holder is null || !holder.HasConfirmedEmail)
            return Result.Success();

        try
        {
            await emailSender.SendAccountExistsNoticeAsync(command.Email, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("The account exists notice for user {UserId} could not be sent.", command.HolderId);
        }

        return Result.Success();
    }
}
