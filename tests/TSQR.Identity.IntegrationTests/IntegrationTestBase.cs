using System.Net.Http.Json;
using TSQR.Common.Authorization;

namespace TSQR.Identity.IntegrationTests;

public abstract class IntegrationTestBase(IdentityDatabaseFixture fixture)
{
    protected static readonly Guid SeededAdminId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    protected DbProbe Db => fixture.Db;

    protected HttpClient Anonymous() => fixture.Api.CreateClient();

    protected HttpClient ClientFor(string token) => fixture.Api.CreateAuthorizedClient(token);

    protected static string AdminToken(Guid sub)
        => TestTokens.Create(sub, Permissions.UsersManage, Permissions.RolesManage);

    protected async Task<Guid> CreateProfileAsync(string firstName = "Ada", string lastName = "Lovelace")
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));
        var response = await client.PutAsJsonAsync(
            "/api/profile",
            new { firstName, lastName, bio = "Test profile" });
        response.EnsureSuccessStatusCode();
        return sub;
    }
}
