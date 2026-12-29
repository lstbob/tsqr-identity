using TSQR.Identity.Application.Commands.Registration;

namespace TSQR.Identity.Api.Registration;

public sealed class RegistrationExpiryService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<RegistrationExpiryService> logger) : BackgroundService
{
    private const int DefaultIntervalSeconds = 300;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = configuration.GetValue("Registration:ExpiryCheckSeconds", DefaultIntervalSeconds);
        if (seconds <= 0)
            throw new InvalidOperationException("Registration:ExpiryCheckSeconds must be greater than 0.");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await ExpireAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task ExpireAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var handler = scope.ServiceProvider
                .GetRequiredService<IInteractor<ExpireRegistrationsCommand, Result<int>>>();
            await handler.ExecuteAsync(new ExpireRegistrationsCommand(), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Expiring registrations failed. {Error}", ex.GetType().Name);
        }
    }
}
