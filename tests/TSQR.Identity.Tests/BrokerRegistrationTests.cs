using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TSQR.Common.Messaging;
using TSQR.Identity.Api.Messaging;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.Tests;

public class BrokerRegistrationTests
{
    private const string BrokerAssembly = "TSQR.Common.Messaging.RabbitMq";

    private static ServiceCollection Register(string? host)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = host,
                ["RabbitMq:Consumer:ServiceName"] = "tsqr-identity",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddIdentityMessaging(configuration);
        return services;
    }

    [Fact]
    public void A_broker_host_registers_the_consumer_the_transport_and_the_publisher()
    {
        var services = Register("broker.test");

        Assert.Contains(services, d => d.ServiceType == typeof(IIntegrationEventTransport));
        Assert.Contains(services, d => d.ImplementationType == typeof(OutboxPublisherService));
        Assert.Contains(services, d =>
            d.ServiceType == typeof(IIntegrationEventHandler<AccountConfirmed>)
            && d.ImplementationType == typeof(AccountConfirmedHandler));
        Assert.Contains(services, d =>
            d.ServiceType == typeof(IIntegrationEventHandler<UserEmailChangeRejected>)
            && d.ImplementationType == typeof(UserEmailChangeRejectedHandler));
        Assert.Contains(services, d =>
            d.ServiceType == typeof(IHostedService) && d.ImplementationFactory is not null);
        Assert.DoesNotContain(services, d =>
            d.ServiceType == typeof(IHostedService)
            && d.ImplementationType?.Assembly.GetName().Name == BrokerAssembly);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_a_broker_host_nothing_is_registered(string? host) => Assert.Empty(Register(host));
}
