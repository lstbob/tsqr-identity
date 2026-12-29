using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TSQR.Identity.Api.Dtos;
using TSQR.Identity.Application.IntegrationEvents;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class UserNameChangedEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    private Task<long> OutboxCountAsync(Guid userId) =>
        Db.ScalarAsync<long>(
            "SELECT COUNT(*) FROM OutboxMessages WHERE EventType LIKE '%UserNameChanged%' AND Payload LIKE @p",
            ("p", $"%{userId}%"));

    private async Task<int> NameVersionAsync(Guid userId) =>
        await Db.ScalarAsync<int>("SELECT NameVersion FROM user_profiles WHERE Id = @id", ("id", userId));

    private HttpClient UserClient(Guid sub) => ClientFor(TestTokens.CreateWithoutPermissions(sub));

    [Fact]
    public async Task Put_profile_writes_the_name_version_and_one_outbox_row()
    {
        var sub = Guid.NewGuid();
        using var client = UserClient(sub);

        var put = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Hopper", null));

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(1, await NameVersionAsync(sub));
        Assert.Equal(1, await OutboxCountAsync(sub));
        var payload = await Db.ScalarAsync<string>(
            "SELECT Payload FROM OutboxMessages WHERE EventType LIKE '%UserNameChanged%' AND Payload LIKE @p",
            ("p", $"%{sub}%"));
        var published = JsonSerializer.Deserialize<UserNameChanged>(
            payload!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(sub, published.UserId);
        Assert.Equal("Grace Hopper", published.FullName);
        Assert.Equal(1, published.NameVersion);
    }

    [Fact]
    public async Task A_repeat_with_the_same_names_adds_no_outbox_row()
    {
        var sub = Guid.NewGuid();
        using var client = UserClient(sub);
        await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Hopper", null));

        var again = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Hopper", "Admiral"));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, await NameVersionAsync(sub));
        Assert.Equal(1, await OutboxCountAsync(sub));

        var renamed = await client.PutAsJsonAsync("/api/profile", new UpdateProfileRequest("Grace", "Murray", null));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(2, await NameVersionAsync(sub));
        Assert.Equal(2, await OutboxCountAsync(sub));
    }

    [Fact]
    public async Task Put_user_writes_the_name_version_and_one_outbox_row()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var versionBefore = await NameVersionAsync(userId);
        var rowsBefore = await OutboxCountAsync(userId);
        using var admin = ClientFor(AdminToken(Guid.NewGuid()));

        var response = await admin.PutAsJsonAsync($"/api/users/{userId}", new UpdateUserRequest("Margaret", "Hamilton"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(versionBefore + 1, await NameVersionAsync(userId));
        Assert.Equal(rowsBefore + 1, await OutboxCountAsync(userId));

        var same = await admin.PutAsJsonAsync($"/api/users/{userId}", new UpdateUserRequest("Margaret", "Hamilton"));
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(versionBefore + 1, await NameVersionAsync(userId));
        Assert.Equal(rowsBefore + 1, await OutboxCountAsync(userId));
    }

    [Fact]
    public async Task Suspend_reinstate_and_avatar_upload_keep_the_name_version()
    {
        var userId = await CreateProfileAsync("Grace", "Hopper");
        var version = await NameVersionAsync(userId);
        Assert.Equal(1, version);
        using var admin = ClientFor(AdminToken(Guid.NewGuid()));

        var suspend = await admin.PostAsJsonAsync(
            $"/api/users/{userId}/suspend",
            new SuspendUserRequest(DateTime.UtcNow.AddDays(7), "Name version check"));
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        Assert.Equal(version, await NameVersionAsync(userId));

        var reinstate = await admin.PostAsync($"/api/users/{userId}/reinstate", content: null);
        Assert.Equal(HttpStatusCode.OK, reinstate.StatusCode);
        Assert.Equal(version, await NameVersionAsync(userId));

        using var client = UserClient(userId);
        var part = new ByteArrayContent(Png);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var upload = await client.PostAsync(
            "/api/profile/avatar", new MultipartFormDataContent { { part, "file", "avatar.png" } });
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        Assert.Equal(version, await NameVersionAsync(userId));
        Assert.Equal(1, await OutboxCountAsync(userId));
    }
}
