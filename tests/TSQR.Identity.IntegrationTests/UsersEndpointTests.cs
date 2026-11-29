using System.Net;
using System.Net.Http.Json;
using TSQR.Identity.Api.Dtos;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class UsersEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task Get_users_returns_seeded_admin_user()
    {
        using var client = ClientFor(AdminToken(Guid.NewGuid()));

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var users = await response.Content.ReadFromJsonAsync<List<UserResponse>>();
        var seeded = Assert.Single(users!, user => user.Id == SeededAdminId.ToString());
        Assert.Equal("Platform", seeded.FirstName);
        Assert.Equal("Administrator", seeded.LastName);
    }

    [Fact]
    public async Task Put_user_updates_names_and_updated_by()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var adminId = Guid.NewGuid();
        using var client = ClientFor(AdminToken(adminId));

        var response = await client.PutAsJsonAsync(
            $"/api/users/{userId}",
            new UpdateUserRequest("Margaret", "Hamilton"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = await Db.RowAsync(
            "SELECT FirstName, LastName, UpdatedBy FROM user_profiles WHERE Id = @Id",
            ("Id", userId));
        Assert.NotNull(row);
        Assert.Equal("Margaret", row["firstname"]);
        Assert.Equal("Hamilton", row["lastname"]);
        Assert.Equal(adminId.ToString(), row["updatedby"]);
    }

    [Fact]
    public async Task Suspend_then_reinstate_changes_lockout_end_and_locked_by()
    {
        var userId = await CreateProfileAsync();
        var adminId = Guid.NewGuid();
        using var client = ClientFor(AdminToken(adminId));

        var suspend = await client.PostAsJsonAsync(
            $"/api/users/{userId}/suspend",
            new SuspendUserRequest(DateTime.UtcNow.AddDays(7), "Integration suspension"));
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);

        var suspended = await Db.RowAsync(
            "SELECT LockoutEnd, LockedBy, LockReason FROM user_profiles WHERE Id = @Id",
            ("Id", userId));
        Assert.NotNull(suspended);
        Assert.NotNull(suspended["lockoutend"]);
        Assert.Equal(adminId.ToString(), suspended["lockedby"]);
        Assert.Equal("Integration suspension", suspended["lockreason"]);

        var reinstate = await client.PostAsync($"/api/users/{userId}/reinstate", content: null);
        Assert.Equal(HttpStatusCode.OK, reinstate.StatusCode);

        var reinstated = await Db.RowAsync(
            "SELECT LockoutEnd, LockedBy, LockReason FROM user_profiles WHERE Id = @Id",
            ("Id", userId));
        Assert.NotNull(reinstated);
        Assert.Null(reinstated["lockoutend"]);
        Assert.Null(reinstated["lockedby"]);
        Assert.Null(reinstated["lockreason"]);
    }

    [Fact]
    public async Task Delete_user_soft_deletes_and_hides_the_user()
    {
        var userId = await CreateProfileAsync();
        var adminId = Guid.NewGuid();
        using var client = ClientFor(AdminToken(adminId));

        var suspend = await client.PostAsJsonAsync(
            $"/api/users/{userId}/suspend",
            new SuspendUserRequest(DateTime.UtcNow.AddDays(7), "Integration suspension"));
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);

        var delete = await client.DeleteAsync($"/api/users/{userId}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);

        var row = await Db.RowAsync(
            "SELECT LockoutEnd, LockedBy, DeletedAt, DeletedBy FROM user_profiles WHERE Id = @Id",
            ("Id", userId));
        Assert.NotNull(row);
        Assert.NotNull(row["lockoutend"]);
        Assert.Equal(adminId.ToString(), row["lockedby"]);
        Assert.NotNull(row["deletedat"]);
        Assert.Equal(adminId.ToString(), row["deletedby"]);

        var byId = await client.GetAsync($"/api/users/{userId}");
        Assert.Equal(HttpStatusCode.NotFound, byId.StatusCode);

        var users = await client.GetFromJsonAsync<List<UserResponse>>("/api/users");
        Assert.DoesNotContain(users!, user => user.Id == userId.ToString());
    }

    [Fact]
    public async Task Get_unknown_user_returns_404()
    {
        using var client = ClientFor(AdminToken(Guid.NewGuid()));

        var response = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
