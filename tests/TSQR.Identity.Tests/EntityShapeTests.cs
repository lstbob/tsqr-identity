using TSQR.Common.DomainKernel;
using TSQR.Identity.Domain.Entities;

namespace TSQR.Identity.Tests;

public class EntityShapeTests
{
    [Fact]
    public void UserProfile_DerivesFromSharedEntityAndImplementsSharedAggregateRoot()
    {
        Assert.True(typeof(Entity<UserProfileId>).IsAssignableFrom(typeof(UserProfile)));
        Assert.True(typeof(IAggregateRoot).IsAssignableFrom(typeof(UserProfile)));
    }

    [Fact]
    public void Role_DerivesFromSharedEntityAndImplementsSharedAggregateRoot()
    {
        Assert.True(typeof(Entity<RoleId>).IsAssignableFrom(typeof(Role)));
        Assert.True(typeof(IAggregateRoot).IsAssignableFrom(typeof(Role)));
    }

    [Fact]
    public void PendingEmailChange_DerivesFromSharedEntityAndImplementsSharedAggregateRoot()
    {
        Assert.True(typeof(Entity<string>).IsAssignableFrom(typeof(PendingEmailChange)));
        Assert.True(typeof(IAggregateRoot).IsAssignableFrom(typeof(PendingEmailChange)));
    }

    [Fact]
    public void DomainAssembly_DeclaresNoIAggregateRootType()
    {
        var types = typeof(UserProfile).Assembly.GetTypes();

        Assert.DoesNotContain(types, t => t.Name == "IAggregateRoot");
        Assert.DoesNotContain(types, t => t.Name == "Entity" || t.Name.StartsWith("Entity`"));
    }
}
