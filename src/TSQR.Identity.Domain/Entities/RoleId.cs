namespace TSQR.Identity.Domain.Entities;

public readonly record struct RoleId(string Value)
{
    public override string ToString() => Value;
}
