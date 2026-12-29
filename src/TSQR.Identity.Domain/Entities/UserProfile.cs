using TSQR.Common.Extensions;

namespace TSQR.Identity.Domain.Entities;

public sealed class UserProfile : Entity<UserProfileId>, IAggregateRoot
{
    public static readonly TimeSpan MaxLockoutDuration = TimeSpan.FromDays(365);
    public static readonly TimeSpan RegistrationLifetime = TimeSpan.FromHours(24);

    public string? FirstName { get; private set; }
    public string? LastName { get; private set; }
    public string? AvatarUrl { get; private set; }
    public string? Bio { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? LockoutEnd { get; private set; }
    public string? LockedBy { get; private set; }
    public string? LockReason { get; private set; }
    public string? CreatedBy { get; private set; }
    public string? UpdatedBy { get; private set; }
    public DateTime? DeletedAt { get; private set; }
    public string? DeletedBy { get; private set; }
    public string? Email { get; private set; }
    public int EmailVersion { get; private set; }
    public int NameVersion { get; private set; }

    public string? FullName
    {
        get
        {
            var parts = new[] { FirstName, LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part))
                .Select(part => part!.Trim())
                .ToList();
            return parts.Count == 0 ? null : string.Join(' ', parts);
        }
    }

    private UserProfile(string id) : base(new UserProfileId(id)) { }

    public static Result<UserProfile> Create(
        string id,
        string? firstName = null,
        string? lastName = null,
        string? avatarUrl = null,
        string? bio = null,
        DateTime? createdAt = null,
        DateTime? updatedAt = null,
        DateTime? lockoutEnd = null,
        string? createdBy = null,
        string? updatedBy = null,
        string? lockedBy = null,
        string? lockReason = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            return new ValidationError(nameof(Id), "A user id is required.");

        if (firstName is not null)
        {
            var firstNameResult = ValueObjects.PersonName.Create(firstName, nameof(FirstName));
            if (firstNameResult.IsFailure)
                return firstNameResult.Error;
        }

        if (lastName is not null)
        {
            var lastNameResult = ValueObjects.PersonName.Create(lastName, nameof(LastName));
            if (lastNameResult.IsFailure)
                return lastNameResult.Error;
        }

        if (avatarUrl is not null)
        {
            var avatarResult = ValueObjects.AvatarUrl.Create(avatarUrl, nameof(AvatarUrl));
            if (avatarResult.IsFailure)
                return avatarResult.Error;
        }

        if (bio is not null)
        {
            var bioResult = ValueObjects.Bio.Create(bio, nameof(Bio));
            if (bioResult.IsFailure)
                return bioResult.Error;
        }

        if (lockoutEnd is not null)
        {
            var lockoutResult = ValidateLockoutEnd(lockoutEnd.Value);
            if (lockoutResult.IsFailure)
                return lockoutResult.Error;
        }

        var now = DateTime.UtcNow;

        return new UserProfile(id)
        {
            FirstName = firstName,
            LastName = lastName,
            AvatarUrl = avatarUrl,
            Bio = bio,
            CreatedAt = createdAt ?? now,
            UpdatedAt = updatedAt ?? now,
            LockoutEnd = lockoutEnd,
            LockedBy = lockedBy,
            LockReason = lockReason,
            CreatedBy = createdBy,
            UpdatedBy = updatedBy ?? createdBy,
        };
    }

    public static Result<UserProfile> Register(
        string id,
        ValueObjects.Email email,
        string fullName,
        string registeredBy)
    {
        if (string.IsNullOrWhiteSpace(id))
            return new ValidationError(nameof(Id), "A user id is required.");

        var (firstName, lastName) = SplitFullName(fullName);
        if (firstName is null)
            return new ValidationError("FullName", "A valid full name is required.");

        var now = DateTime.UtcNow;

        return new UserProfile(id)
        {
            FirstName = firstName,
            LastName = lastName,
            Email = email.Value,
            EmailVersion = 0,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = registeredBy,
            UpdatedBy = registeredBy,
        };
    }

    public static UserProfile Rehydrate(
        string id,
        string? firstName,
        string? lastName,
        string? avatarUrl,
        string? bio,
        DateTime createdAt,
        DateTime updatedAt,
        DateTime? lockoutEnd,
        string? lockedBy,
        string? lockReason,
        string? createdBy,
        string? updatedBy,
        DateTime? deletedAt,
        string? deletedBy,
        string? email = null,
        int emailVersion = 0,
        int nameVersion = 0) => new(id)
        {
            FirstName = firstName,
            LastName = lastName,
            AvatarUrl = avatarUrl,
            Bio = bio,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            LockoutEnd = lockoutEnd,
            LockedBy = lockedBy,
            LockReason = lockReason,
            CreatedBy = createdBy,
            UpdatedBy = updatedBy,
            DeletedAt = deletedAt,
            DeletedBy = deletedBy,
            Email = email,
            EmailVersion = emailVersion,
            NameVersion = nameVersion,
        };

    public bool HasConfirmedEmail => Email is not null && EmailVersion > 0;

    public bool IsPendingRegistration => DeletedAt is null && Email is not null && EmailVersion == 0;

    public bool IsRegistrationExpired(DateTime now) => now >= CreatedAt + RegistrationLifetime;

    public Result ExpireRegistration(DateTime now, string deletedBy)
    {
        if (!IsPendingRegistration)
            return new DomainError("RegistrationNotPending", "The profile is not a pending registration.");

        if (!IsRegistrationExpired(now))
            return new DomainError("RegistrationNotExpired", "The registration has not expired yet.");

        DeletedAt = now;
        DeletedBy = deletedBy;
        Email = null;
        FirstName = null;
        LastName = null;
        UpdatedAt = now;
        UpdatedBy = deletedBy;
        return Result.Success();
    }

    public bool ConfirmAccount(ValueObjects.Email? email, string? fullName, string confirmedBy)
    {
        var changed = false;

        if (!HasConfirmedEmail && Email is not null && EmailVersion == 0)
        {
            EmailVersion = 1;
            changed = true;
        }
        else if (email is not null && !HasConfirmedEmail)
        {
            Email = email.Value;
            EmailVersion += 1;
            changed = true;
        }

        if (FirstName is null && LastName is null)
        {
            var (firstName, lastName) = SplitFullName(fullName);
            if (firstName is not null)
            {
                FirstName = firstName;
                LastName = lastName;
                changed = true;
            }
        }

        if (changed)
        {
            UpdatedBy = confirmedBy;
            UpdatedAt = DateTime.UtcNow;
        }

        return changed;
    }

    public Result ChangeEmail(ValueObjects.Email newEmail, string changedBy)
    {
        if (string.Equals(Email, newEmail.Value, StringComparison.Ordinal))
            return new ValidationError(nameof(Email), "The new email equals the current email.");

        Email = newEmail.Value;
        EmailVersion += 1;
        UpdatedBy = changedBy;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public bool IsCurrentEmail(string email, int version)
    {
        var normalised = ValueObjects.Email.Create(email, nameof(Email));
        return normalised.IsSuccess
            && string.Equals(Email, normalised.Value.Value, StringComparison.Ordinal)
            && EmailVersion == version;
    }

    public Result RestoreEmail(string rejectedEmail, int rejectedVersion, string? previousEmail, string restoredBy)
    {
        if (!IsCurrentEmail(rejectedEmail, rejectedVersion))
            return new DomainError("StaleEmailChangeRejection", "The rejected email change is not the current one.");

        Email = previousEmail;
        EmailVersion += 1;
        UpdatedBy = restoredBy;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public Result UpdateProfile(
        string? firstName = null,
        string? lastName = null,
        string? bio = null,
        string? updatedBy = null)
    {
        if (firstName is not null)
        {
            var firstNameResult = ValueObjects.PersonName.Create(firstName, nameof(FirstName));
            if (firstNameResult.IsFailure)
                return firstNameResult.Error;
        }

        if (lastName is not null)
        {
            var lastNameResult = ValueObjects.PersonName.Create(lastName, nameof(LastName));
            if (lastNameResult.IsFailure)
                return lastNameResult.Error;
        }

        if (bio is not null)
        {
            var bioResult = ValueObjects.Bio.Create(bio, nameof(Bio));
            if (bioResult.IsFailure)
                return bioResult.Error;
        }

        if (updatedBy is not null)
        {
            var actorResult = updatedBy.Validate(nameof(UpdatedBy));
            if (actorResult.IsFailure)
                return actorResult.Error;
        }

        var previousFullName = FullName;

        if (firstName is not null)
            FirstName = firstName;

        if (lastName is not null)
            LastName = lastName;

        if (bio is not null)
            Bio = bio;

        if (updatedBy is not null)
            UpdatedBy = updatedBy;

        var newFullName = FullName;
        if (newFullName is not null && !string.Equals(previousFullName, newFullName, StringComparison.Ordinal))
            NameVersion += 1;

        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public Result SetAvatar(string avatarUrl, string? updatedBy = null)
    {
        var avatarResult = ValueObjects.AvatarUrl.Create(avatarUrl, nameof(AvatarUrl));
        if (avatarResult.IsFailure)
            return avatarResult.Error;

        if (updatedBy is not null)
        {
            var actorResult = updatedBy.Validate(nameof(UpdatedBy));
            if (actorResult.IsFailure)
                return actorResult.Error;

            UpdatedBy = updatedBy;
        }

        AvatarUrl = avatarUrl;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public Result Suspend(DateTime until, string reason, string lockedBy)
    {
        var lockoutResult = ValidateLockoutEnd(until);
        if (lockoutResult.IsFailure)
            return lockoutResult.Error;

        var reasonResult = reason.Validate(nameof(LockReason));
        if (reasonResult.IsFailure)
            return reasonResult.Error;

        var lockedByResult = lockedBy.Validate(nameof(LockedBy));
        if (lockedByResult.IsFailure)
            return lockedByResult.Error;

        if (LockoutEnd is not null && LockoutEnd > DateTime.UtcNow)
            return new DomainError(nameof(LockoutEnd), "User is already suspended.");

        LockoutEnd = until;
        LockReason = reason;
        LockedBy = lockedBy;
        UpdatedBy = lockedBy;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public Result Reinstate(string updatedBy)
    {
        var actorResult = updatedBy.Validate(nameof(UpdatedBy));
        if (actorResult.IsFailure)
            return actorResult.Error;

        if (LockoutEnd is null)
            return new DomainError(nameof(LockoutEnd), "User is not suspended.");

        LockoutEnd = null;
        LockReason = null;
        LockedBy = null;
        UpdatedBy = updatedBy;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    private static (string? FirstName, string? LastName) SplitFullName(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var names = parts.Select(part => ValueObjects.PersonName.Create(part)).ToList();
        if (names.Count == 0 || names.Any(name => name.IsFailure))
            return (null, null);

        return (names[0].Value.Value, names.Count == 2 ? names[1].Value.Value : null);
    }

    private static Result ValidateLockoutEnd(DateTime until)
    {
        var notPastResult = until.ValidateNotInPast(nameof(LockoutEnd));
        if (notPastResult.IsFailure)
            return notPastResult.Error;

        if (until > DateTime.UtcNow.Add(MaxLockoutDuration))
            return new ValidationError(
                nameof(LockoutEnd),
                $"Lockout end cannot be more than {MaxLockoutDuration.TotalDays:0} days in the future.");

        return Result.Success();
    }
}
