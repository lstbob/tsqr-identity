namespace TSQR.Identity.Infrastructure.Options;

public sealed class AutheoOptions
{
    public string BaseUrl { get; set; } = "http://localhost:5068";

    /// <summary>
    /// Identity's own credential for autheo's internal endpoints. External
    /// callers never receive this value.
    /// </summary>
    public string ServiceCredential { get; set; } = string.Empty;
}
