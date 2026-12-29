using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace TSQR.Identity.Api.RateLimiting;

public sealed class RegisterRateLimitOptions
{
    public const string SectionName = "RateLimiting:Register";

    public int PermitLimit { get; set; } = 5;
    public int WindowSeconds { get; set; } = 3600;
}

public sealed class RegisterRateLimitOptionsValidator : IValidateOptions<RegisterRateLimitOptions>
{
    public ValidateOptionsResult Validate(string? name, RegisterRateLimitOptions options)
    {
        if (options.PermitLimit <= 0)
            return ValidateOptionsResult.Fail($"{RegisterRateLimitOptions.SectionName}:PermitLimit must be greater than 0.");

        if (options.WindowSeconds <= 0)
            return ValidateOptionsResult.Fail($"{RegisterRateLimitOptions.SectionName}:WindowSeconds must be greater than 0.");

        return ValidateOptionsResult.Success;
    }
}

public static class RegisterRateLimit
{
    public const string PolicyName = "identity-register";

    public static IServiceCollection AddRegisterRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RegisterRateLimitOptions>()
            .Bind(configuration.GetSection(RegisterRateLimitOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RegisterRateLimitOptions>, RegisterRateLimitOptionsValidator>();
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RegisterRateLimitOptions>>((limiter, register) =>
            {
                var settings = register.Value;
                limiter.AddPolicy(PolicyName, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = settings.PermitLimit,
                            Window = TimeSpan.FromSeconds(settings.WindowSeconds),
                            QueueLimit = 0,
                        }));
            });
        return services;
    }
}
