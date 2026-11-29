using System.Net;
using TSQR.Common.Authorization;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class AuthorizationPipelineTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task Get_users_without_token_returns_401()
    {
        using var client = Anonymous();

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_users_with_token_without_permission_returns_403()
    {
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(Guid.NewGuid()));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Get_roles_with_users_manage_only_returns_403()
    {
        using var client = ClientFor(TestTokens.Create(Guid.NewGuid(), Permissions.UsersManage));

        var response = await client.GetAsync("/api/roles");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Get_users_with_wrong_signature_returns_401()
    {
        using var client = ClientFor(TestTokens.CreateSignedByOtherKey(Guid.NewGuid(), Permissions.UsersManage));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_users_with_symmetric_signature_returns_401()
    {
        using var client = ClientFor(TestTokens.CreateSymmetric(Guid.NewGuid(), Permissions.UsersManage));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_users_with_expired_token_returns_401()
    {
        using var client = ClientFor(TestTokens.CreateExpired(Guid.NewGuid(), Permissions.UsersManage));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_users_with_wrong_audience_returns_401()
    {
        using var client = ClientFor(TestTokens.CreateWithWrongAudience(Guid.NewGuid(), Permissions.UsersManage));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_users_with_role_claim_admin_and_no_permission_claim_returns_200()
    {
        using var client = ClientFor(TestTokens.CreateWithRole(Guid.NewGuid(), "Admin"));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
