using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class AvatarEndpointTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] Gif = [.. "GIF89a"u8, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x3B];

    private static string AvatarsDir => Path.Combine(Directory.GetCurrentDirectory(), "avatars");

    private static string[] FilesOf(Guid id) =>
        Directory.Exists(AvatarsDir) ? Directory.GetFiles(AvatarsDir, $"{id}.*") : [];

    private static Task<HttpResponseMessage> Upload(HttpClient client, string fileName, byte[] bytes)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return client.PostAsync("/api/profile/avatar", new MultipartFormDataContent { { part, "file", fileName } });
    }

    [Fact]
    public async Task Text_file_renamed_png_upload_returns_400_and_stores_no_file()
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));

        var response = await Upload(client, "avatar.png", Encoding.UTF8.GetBytes("this is not an image"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(FilesOf(sub));
    }

    [Fact]
    public async Task Png_content_named_gif_upload_returns_400_and_stores_no_file()
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));

        var response = await Upload(client, "avatar.gif", Png);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(FilesOf(sub));
    }

    [Fact]
    public async Task Png_upload_is_served_with_content_type_and_nosniff()
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));

        var upload = await Upload(client, "avatar.png", Png);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);

        using var anonymous = Anonymous();
        var get = await anonymous.GetAsync($"/api/profile/avatar/{sub}");

        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("image/png", get.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(get.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Png_upload_then_gif_upload_leaves_only_the_gif_file()
    {
        var sub = Guid.NewGuid();
        using var client = ClientFor(TestTokens.CreateWithoutPermissions(sub));

        Assert.Equal(HttpStatusCode.OK, (await Upload(client, "avatar.png", Png)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload(client, "avatar.gif", Gif)).StatusCode);

        var files = FilesOf(sub);
        Assert.Equal(".gif", Path.GetExtension(Assert.Single(files)));

        using var anonymous = Anonymous();
        var get = await anonymous.GetAsync($"/api/profile/avatar/{sub}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("image/gif", get.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("not-a-guid")]
    [InlineData("%2A")]
    public async Task Get_avatar_with_a_user_id_that_is_not_a_guid_returns_404(string segment)
    {
        using var anonymous = Anonymous();

        var response = await anonymous.GetAsync($"/api/profile/avatar/{segment}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
