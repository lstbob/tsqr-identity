namespace TSQR.Identity.Domain.Entities;

/// <summary>
/// A pending request to move a user's login email to a new address. The raw
/// confirmation token is never stored; only its SHA-256 hash is persisted.
/// </summary>
public sealed class PendingEmailChange : Entity<string>, IAggregateRoot
{
    public string UserId { get; private set; } = string.Empty;
    public string NewEmail { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public bool IsConfirmed { get; private set; }
    public string? PreviousEmail { get; private set; }

    private PendingEmailChange(string id) : base(id) { }

    public static Result<PendingEmailChange> Create(
        string userId,
        string newEmail,
        string tokenHash,
        DateTime expiresAt,
        DateTime? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return new ValidationError(nameof(UserId), "User id must be provided.");
        if (string.IsNullOrWhiteSpace(tokenHash))
            return new ValidationError(nameof(TokenHash), "Token hash must be provided.");

        var emailResult = Email.Create(newEmail, nameof(NewEmail));
        if (emailResult.IsFailure)
            return emailResult.Error;

        var now = createdAt ?? DateTime.UtcNow;
        if (expiresAt <= now)
            return new ValidationError(nameof(ExpiresAt), "Expiry must be in the future.");

        return new PendingEmailChange(Guid.NewGuid().ToString("N"))
        {
            UserId = userId,
            NewEmail = emailResult.Value.Value,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = now,
            IsConfirmed = false,
        };
    }

    public static PendingEmailChange Rehydrate(
        string id,
        string userId,
        string newEmail,
        string tokenHash,
        DateTime expiresAt,
        DateTime createdAt,
        bool isConfirmed,
        string? previousEmail = null) => new(id)
        {
            UserId = userId,
            NewEmail = newEmail,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = createdAt,
            IsConfirmed = isConfirmed,
            PreviousEmail = previousEmail,
        };

    public bool IsExpired(DateTime utcNow) => ExpiresAt <= utcNow;

    public bool IsActive(DateTime utcNow) => !IsConfirmed && !IsExpired(utcNow);

    public Result Confirm(string? previousEmail = null)
    {
        if (IsConfirmed)
            return new DomainError(nameof(IsConfirmed), "The email change has already been confirmed.");

        IsConfirmed = true;
        PreviousEmail = previousEmail;
        return Result.Success();
    }
}
