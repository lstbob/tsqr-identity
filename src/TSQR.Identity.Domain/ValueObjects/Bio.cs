namespace TSQR.Identity.Domain.ValueObjects;

public sealed record Bio
{
    public const int MaxLength = 500;

    public string Value { get; }

    private Bio(string value) => Value = value;

    public static Result<Bio> Create(string? value, string field = nameof(Bio))
    {
        if (value is null)
            return new ValidationError(field, $"{field} is required.");
        if (value.Length > MaxLength)
            return new ValidationError(field, $"{field} must be at most {MaxLength} characters.");

        return new Bio(value);
    }

    public override string ToString() => Value;
}
