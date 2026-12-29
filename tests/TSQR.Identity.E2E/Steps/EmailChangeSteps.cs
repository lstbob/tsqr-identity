using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Reqnroll;
using TSQR.Identity.E2E.Support;

namespace TSQR.Identity.E2E.Steps;

[Binding]
public sealed class EmailChangeSteps(ScenarioState state)
{
    private const string NoticeSubject = "sign-in email was changed";

    [Given("my email was changed and confirmed to a first unique address")]
    public async Task GivenMyEmailWasChangedAndConfirmedToAFirstUniqueAddress()
    {
        var address = UniqueAddress();
        var token = await RequestAsync(address);
        state.FirstAddress = address;
        state.FirstConfirmationToken = token;
        state.AdminEmailChanged = true;
        var response = await ConfirmAsync(address, token);
        Assert.True(response.IsSuccessStatusCode, $"The first email change failed with status {(int)response.StatusCode}.");
    }

    [Given("I asked to change my email to a second unique address")]
    public async Task GivenIAskedToChangeMyEmailToASecondUniqueAddress()
    {
        var address = UniqueAddress();
        state.SecondAddress = address;
        state.PendingToken = await RequestAsync(address);
    }

    [When("I confirm the email change with the token from the confirmation mail")]
    public async Task WhenIConfirmTheEmailChangeWithTheTokenFromTheConfirmationMail()
    {
        var response = await ConfirmAsync(state.SecondAddress!, state.PendingToken!);
        state.Response?.Dispose();
        state.Response = response;
        state.Body = await response.Content.ReadAsStringAsync();
        state.Json?.Dispose();
        state.Json = null;
    }

    [Then("the first unique address receives a message that the sign-in email changed")]
    public async Task ThenTheFirstUniqueAddressReceivesAMessageThatTheSignInEmailChanged()
    {
        var notice = await MailCatcher.WaitForAsync(
            state.FirstAddress!,
            m => m.Subject.Contains(NoticeSubject, StringComparison.OrdinalIgnoreCase));
        state.NoticeText = notice.Subject + "\n" + notice.Text;
        Assert.Contains("sign-in", notice.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Then("that message contains no confirmation token")]
    public void ThenThatMessageContainsNoConfirmationToken()
    {
        Assert.False(string.IsNullOrEmpty(state.NoticeText), "No notice was read.");
        Assert.DoesNotContain("token=", state.NoticeText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(state.FirstConfirmationToken!, state.NoticeText);
        Assert.DoesNotContain(state.PendingToken!, state.NoticeText);
    }

    [AfterScenario(Order = 100)]
    public async Task RestoreTheAdminEmail()
    {
        if (!state.AdminEmailChanged || state.AccessToken is null)
            return;

        var token = await RequestAsync(E2EConfig.AdminEmail);
        var response = await ConfirmAsync(E2EConfig.AdminEmail, token);
        Assert.True(
            response.IsSuccessStatusCode,
            $"The admin email was not restored: status {(int)response.StatusCode}.");
        state.AdminEmailChanged = false;
    }

    private static string UniqueAddress() => $"e2e-{Guid.NewGuid():N}@example.org";

    private async Task<string> RequestAsync(string address)
    {
        var known = await MailCatcher.KnownIdsAsync(address);
        var response = await SendAsync("/api/profile/email", new { newEmail = address });
        Assert.True(response.IsSuccessStatusCode, $"The email change request failed with status {(int)response.StatusCode}.");
        var mail = await MailCatcher.WaitForAsync(
            address, m => MailCatcher.ExtractToken(m.Text) is not null, known);
        return MailCatcher.ExtractToken(mail.Text)!;
    }

    private Task<HttpResponseMessage> ConfirmAsync(string address, string token) =>
        SendAsync("/api/profile/email/confirm", new { newEmail = address, token });

    private async Task<HttpResponseMessage> SendAsync(string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path.TrimStart('/'));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", state.AccessToken);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return await state.Api.SendAsync(request);
    }
}
