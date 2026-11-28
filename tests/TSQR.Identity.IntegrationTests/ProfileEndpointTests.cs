using System.Net;
using System.Net.Http.Json;
using TSQR.Identity.Api.Dtos;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class ProfileEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task Put_profile_creates_profile_and_get_returns_it()
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));

        var put = await client.PutAsJsonAsync(
            "/api/profile",
            new UpdateProfileRequest("Katherine", "Johnson", "Mathematician"));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var row = await Db.RowAsync(
            "SELECT FirstName, LastName, Bio, UpdatedBy FROM user_profiles WHERE Id = @Id",
            ("Id", sub));
        Assert.NotNull(row);
        Assert.Equal("Katherine", row["firstname"]);
        Assert.Equal(sub.ToString(), row["updatedby"]);

        var get = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var body = await get.Content.ReadAsStringAsync();
        Assert.Contains("Katherine", body);
        Assert.Contains("Johnson", body);
        Assert.Contains("Mathematician", body);
    }

    [Fact]
    public async Task Put_profile_with_101_character_first_name_returns_400()
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));

        var response = await client.PutAsJsonAsync(
            "/api/profile",
            new UpdateProfileRequest(new string('a', 101), "Johnson", null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var count = await Db.ScalarAsync<long>(
            "SELECT COUNT(1) FROM user_profiles WHERE Id = @Id",
            ("Id", sub));
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Get_profile_without_token_returns_401()
    {
        using var client = Anonymous();

        var response = await client.GetAsync("/api/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
