using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Reqnroll;
using TSQR.Identity.E2E.Support;

namespace TSQR.Identity.E2E.Steps;

[Binding]
public sealed class ApiSteps(ScenarioState state)
{
    private static readonly SemaphoreSlim AdminSignIn = new(1, 1);
    private static string? adminToken;

    [Given("I am signed in as the admin")]
    public async Task GivenIAmSignedInAsTheAdmin()
    {
        await AdminSignIn.WaitAsync();
        try
        {
            if (adminToken is null)
            {
                var body = JsonSerializer.Serialize(new { email = E2EConfig.AdminEmail, password = E2EConfig.AdminPassword });
                await Send(HttpMethod.Post, "/api/auth/login", body, authorize: false);
                Assert.True(Response.IsSuccessStatusCode, $"Admin sign-in failed with status {(int)Response.StatusCode}.");

                using var json = JsonDocument.Parse(state.Body!);
                adminToken = json.RootElement.GetProperty("accessToken").GetString();
            }
        }
        finally
        {
            AdminSignIn.Release();
        }

        state.AccessToken = adminToken;
    }

    [Given("I am not signed in")]
    public void GivenIAmNotSignedIn() => state.AccessToken = null;

    [When("I send a GET request to {string}")]
    public Task WhenIGet(string path) => Send(HttpMethod.Get, path, null);

    [When("I send a POST request to {string} with body:")]
    public Task WhenIPost(string path, string body) => Send(HttpMethod.Post, path, body);

    [When("I send a PATCH request to {string} with body:")]
    public Task WhenIPatch(string path, string body) => Send(HttpMethod.Patch, path, body);

    [When("I send a PUT request to {string} with body:")]
    public Task WhenIPut(string path, string body) => Send(HttpMethod.Put, path, body);

    [When("I send a DELETE request to {string}")]
    public Task WhenIDelete(string path) => Send(HttpMethod.Delete, path, null);

    [When("I upload the avatar {string} with text content {string}")]
    public Task WhenIUploadTextAvatar(string fileName, string content) =>
        Upload(fileName, Encoding.UTF8.GetBytes(content));

    [When("I upload the avatar {string} with a valid {string} image")]
    public Task WhenIUploadValidAvatar(string fileName, string type) => Upload(fileName, ValidImage(type));

    [Then("the response status is {int}")]
    public void ThenTheResponseStatusIs(int status) => Assert.Equal(status, (int)Response.StatusCode);

    [Then("the response status is not a server error")]
    public void ThenTheResponseStatusIsNotAServerError() =>
        Assert.True((int)Response.StatusCode < 500, $"Status was {(int)Response.StatusCode}.");

    [Then("the response JSON has {string}")]
    public void ThenTheResponseJsonHas(string jsonPath) =>
        Assert.True(TryResolve(jsonPath, out _), $"The response JSON has no value at \"{jsonPath}\".");

    [Then("the response JSON {string} is {string}")]
    public void ThenTheResponseJsonIs(string jsonPath, string value)
    {
        Assert.True(TryResolve(jsonPath, out var element), $"The response JSON has no value at \"{jsonPath}\".");
        var actual = element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();
        Assert.Equal(value, actual);
    }

    [Then("the response header {string} is {string}")]
    public void ThenTheResponseHeaderIs(string name, string value)
    {
        Assert.True(TryGetHeader(name, out var actual), $"The response has no header \"{name}\".");
        Assert.Equal(value, actual);
    }

    [Then("the response header {string} exists")]
    public void ThenTheResponseHeaderExists(string name) =>
        Assert.True(TryGetHeader(name, out _), $"The response has no header \"{name}\".");

    private static byte[] ValidImage(string type) => type switch
    {
        "jpeg" => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0xFF, 0xD9],
        "png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52],
        "gif" => [.. "GIF89a"u8, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x3B],
        "webp" => [.. "RIFF"u8, 0x16, 0x00, 0x00, 0x00, .. "WEBP"u8, .. "VP8 "u8, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00],
        _ => throw new ArgumentException($"Unknown image type \"{type}\".", nameof(type)),
    };

    private async Task Upload(string fileName, byte[] bytes)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/profile/avatar");
        if (state.AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", state.AccessToken);
        }

        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content = new MultipartFormDataContent { { part, "file", fileName } };

        state.Response?.Dispose();
        state.Response = await state.Api.SendAsync(request);
        state.Body = await state.Response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
    }

    private HttpResponseMessage Response => state.Response ?? throw new InvalidOperationException("No request was sent.");

    private async Task Send(HttpMethod method, string path, string? body, bool authorize = true)
    {
        using var request = new HttpRequestMessage(method, path.TrimStart('/'));
        if (authorize && state.AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", state.AccessToken);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        state.Response?.Dispose();
        state.Response = await state.Api.SendAsync(request);
        state.Body = await state.Response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
    }

    private bool TryGetHeader(string name, out string? value)
    {
        value = null;
        if (Response.Headers.TryGetValues(name, out var values) || Response.Content.Headers.TryGetValues(name, out values))
        {
            value = string.Join(",", values);
            return true;
        }

        return false;
    }

    private bool TryResolve(string jsonPath, out JsonElement element)
    {
        state.Json ??= JsonDocument.Parse(state.Body ?? string.Empty);
        element = state.Json.RootElement;
        foreach (var segment in jsonPath.Split('.'))
        {
            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(segment, out var child))
            {
                element = child;
            }
            else if (element.ValueKind == JsonValueKind.Array
                     && int.TryParse(segment, out var index)
                     && index >= 0
                     && index < element.GetArrayLength())
            {
                element = element[index];
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
