using Microsoft.Extensions.Logging;
using TSQR.Common.Messaging;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.Application.Commands.Registration;

public record HandleRepeatedRegistrationCommand(string HolderId, string Email);

public class HandleRepeatedRegistrationCommandHandler(
    IProfileRepository profiles,
    IEmailSender emailSender,
    ICrossDomainEventBus bus,
    IUnitOfWork uow,
    TimeProvider timeProvider,
    ILogger<HandleRepeatedRegistrationCommandHandler> logger) : IInteractor<HandleRepeatedRegistrationCommand, Result>
{
    public async Task<Result> ExecuteAsync(HandleRepeatedRegistrationCommand command, CancellationToken ct = default)
    {
        var holder = await profiles.GetByIdAsync(command.HolderId, ct);
        if (holder is null)
            return Result.Success();

        if (holder.IsPendingRegistration)
            await PublishAgainAsync(holder, ct);
        else if (holder.HasConfirmedEmail)
            await SendNoticeAsync(command, ct);

        return Result.Success();
    }

    private async Task PublishAgainAsync(UserProfile holder, CancellationToken ct)
    {
        if (holder.IsRegistrationExpired(timeProvider.GetUtcNow().UtcDateTime) || holder.FullName is null)
            return;

        await bus.PublishAsync(
            new UserRegistered(Guid.Parse(holder.Id.Value), holder.Email!, holder.FullName)
            {
                OccurredOn = DateTime.SpecifyKind(holder.CreatedAt, DateTimeKind.Utc),
            },
            ct);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation("The registration of user {UserId} is published again.", holder.Id.Value);
    }

    private async Task SendNoticeAsync(HandleRepeatedRegistrationCommand command, CancellationToken ct)
    {
        try
        {
            await emailSender.SendAccountExistsNoticeAsync(command.Email, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("The account exists notice for user {UserId} could not be sent.", command.HolderId);
        }
    }
}
