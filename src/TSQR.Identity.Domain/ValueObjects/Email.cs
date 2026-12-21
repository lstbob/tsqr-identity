using System.Net.Mail;

namespace TSQR.Identity.Domain.ValueObjects;

public sealed record Email
{
    public const int MaxLength = 200;

    public string Value { get; }

    private Email(string value) => Value = value;

    public static Result<Email> Create(string? value, string field = nameof(Email))
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxLength || !MailAddress.TryCreate(trimmed, out _))
            return new ValidationError(field, "A valid email address is required.");

        return new Email(trimmed.ToLowerInvariant());
    }

    public override string ToString() => Value;
}
