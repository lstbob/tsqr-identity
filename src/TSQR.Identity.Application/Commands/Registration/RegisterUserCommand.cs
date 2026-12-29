using Microsoft.Extensions.Logging;
using TSQR.Common.Messaging;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.Application.Commands.Registration;

public record RegisterUserCommand(string? Email, string? FullName);

public class RegisterUserCommandHandler(
    IProfileRepository profiles,
    ICrossDomainEventBus bus,
    IRepeatedRegistrations repeated,
    IUnitOfWork uow,
    ILogger<RegisterUserCommandHandler> logger) : IInteractor<RegisterUserCommand, Result>
{
    public async Task<Result> ExecuteAsync(RegisterUserCommand command, CancellationToken ct = default)
    {
        var emailResult = Email.Create(command.Email, "Email");
        if (emailResult.IsFailure)
            return emailResult.Error;

        var email = emailResult.Value;
        var userId = Guid.NewGuid().ToString();

        var registered = UserProfile.Register(userId, email, command.FullName ?? string.Empty, userId);
        if (registered.IsFailure)
            return registered.Error;

        var profile = registered.Value;

        var holderId = await profiles.FindEmailHolderAsync(email.Value, userId, ct);
        if (holderId is not null)
        {
            repeated.Enqueue(holderId, email.Value);
            return Result.Success();
        }

        if (!await profiles.TryRegisterAsync(profile, ct))
            return Result.Success();

        await bus.PublishAsync(new UserRegistered(Guid.Parse(userId), email.Value, profile.FullName!), ct);
        await uow.SaveChangesAsync(ct);

        logger.LogInformation("User {UserId} registered.", userId);
        return Result.Success();
    }
}
