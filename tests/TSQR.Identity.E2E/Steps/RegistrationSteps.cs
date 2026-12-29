using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Reqnroll;
using TSQR.Identity.E2E.Support;

namespace TSQR.Identity.E2E.Steps;

[Binding]
public sealed class RegistrationSteps(ScenarioState state)
{
    private const string AccountExistsSubject = "account already exists";

    [When("I register a fresh unique address with the full name {string} and the password {string}")]
    public Task WhenIRegisterAFreshUniqueAddressWithThePassword(string fullName, string password) =>
        RegisterAsync(UniqueAddress(), fullName, password);

    [Given("I registered a fresh unique address with the full name {string}")]
    public async Task GivenIRegisteredAFreshUniqueAddress(string fullName)
    {
        await RegisterAsync(UniqueAddress(), fullName, null);
        Assert.Equal(202, (int)state.Response!.StatusCode);
        state.FreshAnswerStatus = (int)state.Response.StatusCode;
        state.FreshAnswerBody = state.Body;
    }

    [When("I register the first unique address with the full name {string}")]
    public Task WhenIRegisterTheFirstUniqueAddress(string fullName) =>
        RegisterAsync(state.FirstAddress!, fullName, null);

    [When("I register the email {string} with the full name {string}")]
    public Task WhenIRegisterTheEmail(string email, string fullName) =>
        RegisterAsync(email, fullName, null);

    [Then("the response body is empty")]
    public void ThenTheResponseBodyIsEmpty() => Assert.Equal(string.Empty, state.Body);

    [Then("the answer has the same status and body as the answer for the fresh address")]
    public void ThenTheAnswerHasTheSameStatusAndBody()
    {
        Assert.NotNull(state.FreshAnswerStatus);
        Assert.Equal(state.FreshAnswerStatus, (int)state.Response!.StatusCode);
        Assert.Equal(state.FreshAnswerBody, state.Body);
    }

    [Then("the first unique address receives a message that the account already exists")]
    public async Task ThenTheFirstUniqueAddressReceivesAnAccountExistsMessage()
    {
        var notice = await MailCatcher.WaitForAsync(
            state.FirstAddress!,
            m => m.Subject.Contains(AccountExistsSubject, StringComparison.OrdinalIgnoreCase));
        state.NoticeText = notice.Subject + "\n" + notice.Text;
    }

    [Then("that message contains no token")]
    public void ThenThatMessageContainsNoToken()
    {
        Assert.False(string.IsNullOrEmpty(state.NoticeText), "No notice was read.");
        Assert.DoesNotContain("token=", state.NoticeText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(state.FirstConfirmationToken!, state.NoticeText);
    }

    private static string UniqueAddress() => $"e2e-{Guid.NewGuid():N}@example.org";

    private async Task RegisterAsync(string email, string fullName, string? password)
    {
        var body = password is null
            ? JsonSerializer.Serialize(new { email, fullName })
            : JsonSerializer.Serialize(new { email, fullName, password });
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/users/register");
        if (state.AccessToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", state.AccessToken);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        state.Response?.Dispose();
        state.Response = await state.Api.SendAsync(request);
        state.Body = await state.Response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
    }
}
