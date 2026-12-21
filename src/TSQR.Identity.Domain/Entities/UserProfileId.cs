namespace TSQR.Identity.Domain.Entities;

public readonly record struct UserProfileId(string Value)
{
    public override string ToString() => Value;
}
