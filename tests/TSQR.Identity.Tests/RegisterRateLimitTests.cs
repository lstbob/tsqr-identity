using TSQR.Identity.Api.RateLimiting;

namespace TSQR.Identity.Tests;

public class RegisterRateLimitTests
{
    [Fact]
    public void The_defaults_are_5_requests_per_3600_seconds()
    {
        var options = new RegisterRateLimitOptions();

        Assert.Equal(5, options.PermitLimit);
        Assert.Equal(3600, options.WindowSeconds);
    }

    [Fact]
    public void The_options_section_and_the_policy_name_are_stable()
    {
        Assert.Equal("RateLimiting:Register", RegisterRateLimitOptions.SectionName);
        Assert.Equal("identity-register", RegisterRateLimit.PolicyName);
    }

    [Fact]
    public void The_defaults_are_valid()
    {
        Assert.True(new RegisterRateLimitOptionsValidator().Validate(null, new RegisterRateLimitOptions()).Succeeded);
    }

    [Theory]
    [InlineData(0, 3600)]
    [InlineData(-1, 3600)]
    [InlineData(5, 0)]
    [InlineData(5, -10)]
    public void The_validator_rejects_values_that_are_not_positive(int permitLimit, int windowSeconds)
    {
        var options = new RegisterRateLimitOptions { PermitLimit = permitLimit, WindowSeconds = windowSeconds };

        Assert.True(new RegisterRateLimitOptionsValidator().Validate(null, options).Failed);
    }
}
