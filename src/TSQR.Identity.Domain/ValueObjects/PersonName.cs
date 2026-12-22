namespace TSQR.Identity.Domain.ValueObjects;

public sealed record PersonName
{
    public const int MaxLength = 100;

    public string Value { get; }

    private PersonName(string value) => Value = value;

    public static Result<PersonName> Create(string? value, string field = nameof(PersonName))
    {
        if (string.IsNullOrWhiteSpace(value))
            return new ValidationError(field, $"{field} is required.");
        if (value.Length > MaxLength)
            return new ValidationError(field, $"{field} must be at most {MaxLength} characters.");

        return new PersonName(value);
    }

    public override string ToString() => Value;
}
