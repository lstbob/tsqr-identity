using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Infrastructure.Options;

namespace TSQR.Identity.Infrastructure.Services;

/// <summary>
/// SMTP delivery adapter used when <see cref="EmailOptions.SmtpHost"/> is
/// configured. The raw token is contained only in the email body.
/// </summary>
public sealed class SmtpEmailSender(
    EmailOptions options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendEmailChangeConfirmationAsync(
        string newEmail,
        string token,
        DateTime expiresAt,
        CancellationToken ct = default)
    {
        await SendAsync(
            newEmail,
            "Confirm your new TownsSquare email address",
            BuildBody(newEmail, token, expiresAt),
            "Email change confirmation",
            ct);
    }

    public Task SendEmailChangedNoticeAsync(string oldEmail, CancellationToken ct = default) =>
        SendAsync(
            oldEmail,
            "Your TownsSquare sign-in email was changed",
            """
            The sign-in email of your TownsSquare account was changed. Sign-in with
            the new address works in a moment.

            If you did not make this change, contact support at once. A password
            reset does not help, because its link goes to the new address.
            """,
            "Email changed notice",
            ct);

    public Task SendEmailChangeRejectedNoticeAsync(string toEmail, CancellationToken ct = default) =>
        SendAsync(
            toEmail,
            "Your TownsSquare email change could not be completed",
            """
            The change of your TownsSquare sign-in email could not be completed.
            Your sign-in email did not change.

            If you still want to change it, request the change again.
            """,
            "Email change rejected notice",
            ct);

    public Task SendAccountExistsNoticeAsync(string toEmail, CancellationToken ct = default) =>
        SendAsync(
            toEmail,
            "Your TownsSquare account already exists",
            """
            Someone asked to register a TownsSquare account with this email address.
            An account with this address exists already.

            To use it, sign in, or choose "Forgot password" on the sign-in page.
            If the request was not yours, ignore this message.
            """,
            "Account exists notice",
            ct);

    private async Task SendAsync(string to, string subject, string body, string kind, CancellationToken ct)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(options.FromAddress, options.FromName),
            Subject = subject,
            Body = body,
            IsBodyHtml = false,
        };
        message.To.Add(to);

        using var client = new SmtpClient(options.SmtpHost, options.SmtpPort)
        {
            EnableSsl = options.SmtpUseSsl,
        };

        if (!string.IsNullOrWhiteSpace(options.SmtpUserName))
        {
            client.Credentials = new NetworkCredential(
                options.SmtpUserName, options.SmtpPassword);
        }

        try
        {
            await client.SendMailAsync(message, ct);
            logger.LogInformation("{Kind} sent.", kind);
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Could not send {Kind}. {Error} {Status} {Cause}",
                kind,
                ex.GetType().Name,
                (ex as SmtpException)?.StatusCode,
                ex.InnerException?.GetType().Name);
            throw;
        }
    }

    private string BuildBody(string newEmail, string token, DateTime expiresAt)
    {
        var confirmation = string.IsNullOrWhiteSpace(options.ConfirmationUrl)
            ? token
            : $"{options.ConfirmationUrl}{(options.ConfirmationUrl.Contains('?') ? '&' : '?')}" +
              $"email={Uri.EscapeDataString(newEmail)}&token={Uri.EscapeDataString(token)}";

        return $"""
            A request was made to change the TownsSquare account email to {newEmail}.

            Confirm the change using this link/code:

            {confirmation}

            This request expires at {expiresAt:u}. If you did not request this
            change, you can ignore this message.
            """;
    }
}
