using TSQR.Common.Messaging;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Domain.Repositories;
using TSQR.Identity.Infrastructure.Dapper;
using TSQR.Identity.Infrastructure.Options;
using TSQR.Identity.Infrastructure.Repositories;
using TSQR.Identity.Infrastructure.Services;

namespace TSQR.Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services,
        string connectionString,
        EmailOptions emailOptions)
    {
        services.AddScoped<ISqlUnitOfWork>(_ => new DapperUnitOfWork(connectionString));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ISqlUnitOfWork>());

        services.AddScoped<IProfileRepository, ProfileRepository>();
        services.AddScoped<IUserAdminRepository, UserAdminRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPendingEmailChangeRepository, PendingEmailChangeRepository>();

        services.AddScoped<IInboxStore, DapperInboxStore>();
        services.AddScoped<IInboxUnitOfWork, SqlInboxUnitOfWork>();
        services.AddScoped<IOutboxStore, DapperOutboxStore>();
        services.AddScoped<ICrossDomainEventBus, OutboxCrossDomainEventBus>();

        services.AddSingleton(emailOptions);
        if (!string.IsNullOrWhiteSpace(emailOptions.SmtpHost))
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        else
            services.AddScoped<IEmailSender, LoggingEmailSender>();

        return services;
    }
}
