using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TSQR.Identity.IntegrationTests;

public sealed class IdentityApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:IdentityDb", connectionString);
        builder.UseSetting("Jwt:PublicKeyBase64", TestTokens.PublicKeyBase64);
        builder.UseSetting("Jwt:Issuer", TestTokens.Issuer);
        builder.UseSetting("Jwt:Audience", TestTokens.Audience);
        builder.UseSetting("Jwt:KeyId", TestTokens.KeyId);
        builder.UseSetting("Autheo:BaseUrl", "http://autheo.invalid");
        builder.UseSetting("RateLimiting:Register:PermitLimit", "1000");
        builder.UseSetting("Registration:ExpiryCheckSeconds", "3600");
    }

    public HttpClient CreateAuthorizedClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
