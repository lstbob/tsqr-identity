namespace TSQR.Identity.Domain.ValueObjects;

public sealed record AvatarUrl
{
    public const int MaxLength = 2048;

    public string Value { get; }

    private AvatarUrl(string value) => Value = value;

    public static Result<AvatarUrl> Create(string? value, string field = nameof(AvatarUrl))
    {
        if (string.IsNullOrWhiteSpace(value))
            return new ValidationError(field, $"{field} is required.");
        if (value.Length > MaxLength)
            return new ValidationError(field, $"{field} must be at most {MaxLength} characters.");

        return new AvatarUrl(value);
    }

    public override string ToString() => Value;
}
