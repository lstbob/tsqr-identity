namespace TSQR.Identity.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class IdentityCollection : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Identity integration";
}
