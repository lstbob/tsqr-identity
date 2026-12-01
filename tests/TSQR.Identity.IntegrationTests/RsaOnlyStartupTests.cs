using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TSQR.Common.Authorization;

namespace TSQR.Identity.IntegrationTests;

public sealed class RsaOnlyStartupTests
{
    private const string BurnedIdentityJwtKey = "ThisIsASecretKeyForTsqrIdentity_MustBeAtLeast32CharactersLong!";

    [Fact]
    public void Identity_refuses_to_start_in_Production_without_an_RS256_public_key()
    {
        using var factory = new RsaOnlyApiFactory("Production", publicKeyBase64: null);

        AssertStartupFailsNamingPublicKeySettings(factory);
    }

    [Fact]
    public void Identity_refuses_to_start_in_Development_without_an_RS256_public_key()
    {
        using var factory = new RsaOnlyApiFactory("Development", publicKeyBase64: null);

        AssertStartupFailsNamingPublicKeySettings(factory);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task Identity_starts_with_an_RS256_public_key_and_rejects_anonymous_requests(string environment)
    {
        using var factory = new RsaOnlyApiFactory(environment, TestTokens.PublicKeyBase64);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task A_token_signed_with_the_burned_identity_key_is_rejected(string environment)
    {
        using var factory = new RsaOnlyApiFactory(environment, TestTokens.PublicKeyBase64);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TokenSignedWithBurnedKey(Permissions.UsersManage));

        using var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static void AssertStartupFailsNamingPublicKeySettings(RsaOnlyApiFactory factory)
    {
        var exception = Record.Exception(() =>
        {
            using var client = factory.CreateClient();
        });

        Assert.NotNull(exception);
        var startupError = ExceptionChain(exception)
            .OfType<InvalidOperationException>()
            .FirstOrDefault(error => error.Message.Contains("Jwt:PublicKey", StringComparison.Ordinal));
        Assert.True(
            startupError is not null,
            $"Expected an InvalidOperationException naming Jwt:PublicKey, got: {exception}");
    }

    private static IEnumerable<Exception> ExceptionChain(Exception exception)
    {
        var pending = new Stack<Exception>();
        pending.Push(exception);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                    pending.Push(inner);
            }
            else if (current.InnerException is not null)
            {
                pending.Push(current.InnerException);
            }
        }
    }

    private static string TokenSignedWithBurnedKey(params string[] permissions)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(BurnedIdentityJwtKey))
        {
            KeyId = TestTokens.KeyId,
        };
        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = TestTokens.Issuer,
            Audience = TestTokens.Audience,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = Guid.NewGuid().ToString(),
                ["permission"] = permissions.ToList(),
            },
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddHours(1),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private sealed class RsaOnlyApiFactory(string environment, string? publicKeyBase64)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:IdentityDb", "Host=localhost;Database=unused;Username=unused");
            builder.UseSetting("Jwt:Issuer", TestTokens.Issuer);
            builder.UseSetting("Jwt:Audience", TestTokens.Audience);
            builder.UseSetting("Autheo:BaseUrl", "http://autheo.invalid");
            if (publicKeyBase64 is not null)
            {
                builder.UseSetting("Jwt:PublicKeyBase64", publicKeyBase64);
                builder.UseSetting("Jwt:KeyId", TestTokens.KeyId);
            }
        }
    }
}
