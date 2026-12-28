using System.Text.Json;
using System.Text.RegularExpressions;

namespace TSQR.Identity.E2E.Support;

public sealed record CaughtMail(string Id, string Subject, string Text);

public static partial class MailCatcher
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri(E2EConfig.MailUrl + "/") };

    public static async Task<HashSet<string>> KnownIdsAsync(string address) =>
        [.. (await SearchAsync(address)).Select(m => m.Id)];

    public static async Task<CaughtMail> WaitForAsync(
        string address,
        Func<CaughtMail, bool> match,
        ISet<string>? ignoreIds = null,
        TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (true)
        {
            var found = (await SearchAsync(address))
                .Where(m => ignoreIds is null || !ignoreIds.Contains(m.Id))
                .FirstOrDefault(match);
            if (found is not null)
                return found;
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException($"No matching mail arrived for the address {address}.");
            await Task.Delay(300);
        }
    }

    public static string? ExtractToken(string text)
    {
        var match = TokenPattern().Match(text);
        return match.Success ? Uri.UnescapeDataString(match.Groups[1].Value) : null;
    }

    private static async Task<List<CaughtMail>> SearchAsync(string address)
    {
        var listJson = await Http.GetStringAsync($"api/v1/search?query={Uri.EscapeDataString("to:" + address)}");
        using var list = JsonDocument.Parse(listJson);
        var mails = new List<CaughtMail>();
        if (!TryGet(list.RootElement, "messages", out var messages))
            return mails;
        foreach (var message in messages.EnumerateArray())
        {
            if (!TryGet(message, "ID", out var id))
                continue;
            var idValue = id.GetString()!;
            var detailJson = await Http.GetStringAsync($"api/v1/message/{Uri.EscapeDataString(idValue)}");
            using var detail = JsonDocument.Parse(detailJson);
            var subject = TryGet(detail.RootElement, "Subject", out var s) ? s.GetString() ?? "" : "";
            var text = TryGet(detail.RootElement, "Text", out var t) ? t.GetString() ?? "" : "";
            mails.Add(new CaughtMail(idValue, subject, text));
        }

        return mails;
    }

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    [GeneratedRegex(@"token=([^&\s""'<>]+)")]
    private static partial Regex TokenPattern();
}
