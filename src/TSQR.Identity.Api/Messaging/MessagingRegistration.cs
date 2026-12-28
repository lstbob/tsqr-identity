using Microsoft.Extensions.DependencyInjection.Extensions;
using TSQR.Common.Messaging;
using TSQR.Common.Messaging.RabbitMq;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.Api.Messaging;

public static class MessagingRegistration
{
    public static IServiceCollection AddIdentityMessaging(
        this IServiceCollection services, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration["RabbitMq:Host"]))
            return services;

        services.TryAddSingleton(TimeProvider.System);
        services.AddTsqrIntegrationEventConsumer(configuration);
        services.AddIntegrationEventHandler<AccountConfirmed, AccountConfirmedHandler>();
        services.AddIntegrationEventHandler<UserEmailChangeRejected, UserEmailChangeRejectedHandler>();
        services.AddTsqrRabbitMqTransport(configuration);
        services.MakeConsumerStartResilient();
        services.AddHostedService<OutboxPublisherService>();
        return services;
    }
}
