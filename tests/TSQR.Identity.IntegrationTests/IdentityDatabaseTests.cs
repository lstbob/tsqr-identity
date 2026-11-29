namespace TSQR.Identity.IntegrationTests;

[Collection(IdentityCollection.Name)]
public sealed class IdentityDatabaseTests(IdentityDatabaseFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task Container_runs_postgresql_16_with_database_tsqr_identity()
    {
        var version = await Db.ScalarAsync<string>("SHOW server_version");
        var database = await Db.ScalarAsync<string>("SELECT current_database()");

        Assert.StartsWith("16.", version);
        Assert.Equal("tsqr_identity", database);
    }

    [Fact]
    public async Task Init_scripts_create_the_schema_and_seed_the_admin_user()
    {
        var roles = await Db.ColumnAsync("SELECT NormalizedName FROM roles ORDER BY NormalizedName");
        Assert.Contains("ADMIN", roles);
        Assert.Contains("REGULAR", roles);

        var permissions = await Db.ScalarAsync<long>(
            "SELECT COUNT(1) FROM roles_permissions WHERE RoleId = 'admin-role'");
        Assert.True(permissions > 0);

        var auditColumn = await Db.ScalarAsync<long>(
            @"SELECT COUNT(1) FROM information_schema.columns
              WHERE table_name = 'user_profiles' AND column_name IN ('lockedby', 'deletedat', 'deletedby')");
        Assert.Equal(3, auditColumn);

        var seeded = await Db.ScalarAsync<long>(
            "SELECT COUNT(1) FROM user_profiles WHERE Id = @Id",
            ("Id", SeededAdminId));
        Assert.Equal(1, seeded);
    }
}
