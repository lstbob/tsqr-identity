using Microsoft.Extensions.DependencyInjection.Extensions;
using TSQR.Common.WebApi;
using TSQR.Identity.Api.Messaging;
using TSQR.Identity.Api.RateLimiting;
using TSQR.Identity.Api.Registration;
using TSQR.Identity.Api.Security;
using TSQR.Identity.Application;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Infrastructure;
using TSQR.Identity.Infrastructure.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddTsqrApiDefaults(options =>
{
    options.ServiceName = "tsqr-identity";
    options.ConnectionStringName = "IdentityDb";
});

var connectionString = builder.Configuration.GetConnectionString("IdentityDb")
    ?? throw new InvalidOperationException("Connection string 'IdentityDb' not found.");

var emailOptions = builder.Configuration.GetSection("Email").Get<EmailOptions>()
    ?? new EmailOptions();

builder.Services.AddIdentityInfrastructure(connectionString, emailOptions);
builder.Services.AddApplicationFeatures();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddIdentityMessaging(builder.Configuration);
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddRegisterRateLimit(builder.Configuration);
builder.Services.AddHostedService<RegistrationExpiryService>();
builder.Services.AddSingleton<RepeatedRegistrationQueue>();
builder.Services.AddSingleton<IRepeatedRegistrations>(sp => sp.GetRequiredService<RepeatedRegistrationQueue>());
builder.Services.AddHostedService<RepeatedRegistrationService>();

var app = builder.Build();

app.UseTsqrApiDefaults();
app.Run();
