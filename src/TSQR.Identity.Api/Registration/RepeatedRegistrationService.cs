using TSQR.Identity.Application.Commands.Registration;

namespace TSQR.Identity.Api.Registration;

public sealed class RepeatedRegistrationService(
    RepeatedRegistrationQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<RepeatedRegistrationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var command in queue.ReadAllAsync(stoppingToken))
                await SendAsync(command, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task SendAsync(HandleRepeatedRegistrationCommand command, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var handler = scope.ServiceProvider
                .GetRequiredService<IInteractor<HandleRepeatedRegistrationCommand, Result>>();
            await handler.ExecuteAsync(command, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "The repeated registration of user {UserId} failed. {Error}", command.HolderId, ex.GetType().Name);
        }
    }
}
