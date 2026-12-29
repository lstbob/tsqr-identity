using Microsoft.Extensions.Logging;
using TSQR.Common.Messaging;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.IntegrationEvents;
using TSQR.Identity.Domain.Entities;
using TSQR.Identity.Domain.Repositories;

namespace TSQR.Identity.Application.Commands.Profile;

public record UpdateProfileCommand(string UserId, string? FirstName, string? LastName, string? Bio);

public class UpdateProfileCommandHandler(
    IProfileRepository profiles,
    ICrossDomainEventBus bus,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    ILogger<UpdateProfileCommandHandler> logger)
    : IInteractor<UpdateProfileCommand, Result>
{
    public async Task<Result> ExecuteAsync(UpdateProfileCommand command, CancellationToken ct = default)
    {
        var actorId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
            return new ValidationError("Actor", "An authenticated user is required.");

        var profile = await profiles.GetByIdAsync(command.UserId, ct);
        var isNew = profile is null;
        if (profile is null)
        {
            if (await profiles.IsDeletedAsync(command.UserId, ct))
                return new NotFoundError(nameof(command.UserId), "User not found.");

            var created = UserProfile.Create(command.UserId, createdBy: actorId);
            if (created.IsFailure)
                return created.Error;
            profile = created.Value;
        }

        var previousVersion = profile.NameVersion;
        var updateResult = profile.UpdateProfile(command.FirstName, command.LastName, command.Bio, actorId);
        if (updateResult.IsFailure)
            return updateResult.Error;

        if (isNew)
        {
            if (!await profiles.CreateAsync(profile, ct))
                return new ConflictError("Profile", "The profile changed while it was saved.");
        }
        else
        {
            var saved = await profiles.SaveProfileAsync(profile, ct);
            if (saved.IsFailure)
                return saved;
        }

        if (profile.NameVersion != previousVersion)
        {
            await bus.PublishAsync(
                new UserNameChanged(Guid.Parse(command.UserId), profile.FullName!, profile.NameVersion), ct);
            logger.LogInformation("The name of user {UserId} changed to version {NameVersion}.", command.UserId, profile.NameVersion);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
