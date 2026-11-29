using System.Net;
using System.Net.Http.Json;
using TSQR.Common.Authorization;
using TSQR.Identity.Api.Dtos;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class RolesEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task Get_roles_returns_seeded_admin_with_users_manage()
    {
        using var client = ClientFor(AdminToken(Guid.NewGuid()));

        var response = await client.GetAsync("/api/roles");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var roles = await response.Content.ReadFromJsonAsync<List<RoleResponse>>();
        var admin = Assert.Single(roles!, role => role.Name == "Admin");
        Assert.Contains(Permissions.UsersManage, admin.Permissions);
        Assert.Contains(Permissions.RolesManage, admin.Permissions);
    }

    [Fact]
    public async Task Post_roles_creates_role_and_roles_permissions_rows()
    {
        var name = $"Role-{Guid.NewGuid():N}";
        using var client = ClientFor(AdminToken(Guid.NewGuid()));

        var create = await client.PostAsJsonAsync(
            "/api/roles",
            new CreateRoleRequest(name, [Permissions.ToolsOperate, Permissions.ToolsManage]));

        Assert.Equal(HttpStatusCode.OK, create.StatusCode);

        var roleId = await Db.ScalarAsync<string>(
            "SELECT Id FROM roles WHERE NormalizedName = @Name",
            ("Name", name.ToUpperInvariant()));
        Assert.NotNull(roleId);

        var stored = await Db.ColumnAsync(
            "SELECT Permission FROM roles_permissions WHERE RoleId = @RoleId ORDER BY Permission",
            ("RoleId", roleId));
        Assert.Equal([Permissions.ToolsManage, Permissions.ToolsOperate], stored);

        var list = await client.GetFromJsonAsync<List<RoleResponse>>("/api/roles");
        var listed = Assert.Single(list!, role => role.Name == name);
        Assert.Equal(
            [Permissions.ToolsManage, Permissions.ToolsOperate],
            listed.Permissions.OrderBy(permission => permission, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Post_roles_with_existing_name_returns_400()
    {
        var name = $"Role-{Guid.NewGuid():N}";
        using var client = ClientFor(AdminToken(Guid.NewGuid()));
        var first = await client.PostAsJsonAsync("/api/roles", new CreateRoleRequest(name, [Permissions.ToolsOperate]));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await client.PostAsJsonAsync("/api/roles", new CreateRoleRequest(name, [Permissions.ToolsOperate]));

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        var count = await Db.ScalarAsync<long>(
            "SELECT COUNT(1) FROM roles WHERE NormalizedName = @Name",
            ("Name", name.ToUpperInvariant()));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Assign_repeat_assign_and_remove_role_update_user_roles()
    {
        var userId = await CreateProfileAsync();
        var adminId = Guid.NewGuid();
        using var client = ClientFor(AdminToken(adminId));
        var request = new AssignRoleRequest(userId.ToString(), "Regular");

        var assign = await client.PostAsJsonAsync("/api/roles/assign", request);
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
        var assignedBy = await Db.ScalarAsync<string>(
            "SELECT AssignedBy FROM user_roles WHERE UserId = @UserId AND RoleId = 'regular-role'",
            ("UserId", userId));
        Assert.Equal(adminId.ToString(), assignedBy);

        var repeat = await client.PostAsJsonAsync("/api/roles/assign", request);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        var rows = await Db.ScalarAsync<long>(
            "SELECT COUNT(1) FROM user_roles WHERE UserId = @UserId AND RoleId = 'regular-role'",
            ("UserId", userId));
        Assert.Equal(1, rows);

        var remove = await client.PostAsJsonAsync("/api/roles/remove", request);
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        var remaining = await Db.ScalarAsync<long>(
            "SELECT COUNT(1) FROM user_roles WHERE UserId = @UserId AND RoleId = 'regular-role'",
            ("UserId", userId));
        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task Assign_unknown_role_returns_404()
    {
        var userId = await CreateProfileAsync();
        using var client = ClientFor(AdminToken(Guid.NewGuid()));

        var response = await client.PostAsJsonAsync(
            "/api/roles/assign",
            new AssignRoleRequest(userId.ToString(), $"Missing-{Guid.NewGuid():N}"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
