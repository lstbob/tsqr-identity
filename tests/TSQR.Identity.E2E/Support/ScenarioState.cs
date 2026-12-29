using System.Text.Json;

namespace TSQR.Identity.E2E.Support;

public sealed class ScenarioState
{
    public HttpClient Api { get; set; } = null!;

    public HttpResponseMessage? Response { get; set; }

    public string? Body { get; set; }

    public JsonDocument? Json { get; set; }

    public string? AccessToken { get; set; }

    public string? FirstAddress { get; set; }

    public string? SecondAddress { get; set; }

    public string? FirstConfirmationToken { get; set; }

    public string? PendingToken { get; set; }

    public string? NoticeText { get; set; }

    public bool AdminEmailChanged { get; set; }

    public int? FreshAnswerStatus { get; set; }

    public string? FreshAnswerBody { get; set; }
}
