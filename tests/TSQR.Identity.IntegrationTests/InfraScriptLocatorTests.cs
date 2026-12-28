namespace TSQR.Identity.IntegrationTests;

public sealed class InfraScriptLocatorTests : IDisposable
{
    private readonly string _workspace = Path.Combine(Path.GetTempPath(), $"identity-infra-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    [Fact]
    public void Locate_fails_and_names_both_searched_folders_when_scripts_are_missing()
    {
        var repo = MakeRepo();
        var configured = Path.Combine(_workspace, "configured");
        Directory.CreateDirectory(configured);

        var error = Assert.Throws<InvalidOperationException>(() => InfraScriptLocator.Locate(configured, repo));

        Assert.Contains(configured, error.Message);
        Assert.Contains(Path.Combine(_workspace, "tsqr-deploy", "infra"), error.Message);
    }

    [Fact]
    public void Locate_names_the_sibling_folder_when_nothing_is_configured()
    {
        var repo = MakeRepo();

        var error = Assert.Throws<InvalidOperationException>(() => InfraScriptLocator.Locate(null, repo));

        Assert.Contains(Path.Combine(_workspace, "tsqr-deploy", "infra"), error.Message);
    }

    [Fact]
    public void Locate_returns_the_configured_folder_when_it_holds_all_scripts()
    {
        var repo = MakeRepo();
        var configured = Path.Combine(_workspace, "configured");
        WriteScripts(configured);

        Assert.Equal(configured, InfraScriptLocator.Locate(configured, repo));
    }

    [Fact]
    public void Locate_falls_back_to_the_sibling_deploy_folder()
    {
        var repo = MakeRepo();
        var sibling = Path.Combine(_workspace, "tsqr-deploy", "infra");
        WriteScripts(sibling);

        Assert.Equal(sibling, InfraScriptLocator.Locate(Path.Combine(_workspace, "missing"), repo));
    }

    [Fact]
    public void Locate_rejects_a_folder_that_lacks_one_script()
    {
        var repo = MakeRepo();
        var configured = Path.Combine(_workspace, "configured");
        WriteScripts(configured);
        File.Delete(Path.Combine(configured, "26-identity-role-permissions.sql"));

        var error = Assert.Throws<InvalidOperationException>(() => InfraScriptLocator.Locate(configured, repo));

        Assert.Contains(configured, error.Message);
    }

    [Fact]
    public void FindMigrations_returns_the_scripts_in_file_name_order()
    {
        var migrations = Path.Combine(_workspace, "migrations", "tsqr_identity");
        Directory.CreateDirectory(migrations);
        foreach (var name in new[] { "0003_c.sql", "0001_a.sql", "0002_b.sql", "baseline.txt" })
            File.WriteAllText(Path.Combine(migrations, name), "SELECT 1;");

        var scripts = InfraScriptLocator.FindMigrations(Path.Combine(_workspace, "infra"));

        Assert.Equal(["0001_a.sql", "0002_b.sql", "0003_c.sql"], scripts.Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindMigrations_names_the_searched_folder_when_no_script_exists(bool folderExists)
    {
        var migrations = Path.Combine(_workspace, "migrations", "tsqr_identity");
        if (folderExists)
            Directory.CreateDirectory(migrations);

        var error = Assert.Throws<InvalidOperationException>(
            () => InfraScriptLocator.FindMigrations(Path.Combine(_workspace, "infra")));

        Assert.Contains(migrations, error.Message);
    }

    private string MakeRepo()
    {
        var repo = Path.Combine(_workspace, "tsqr-identity");
        Directory.CreateDirectory(repo);
        return repo;
    }

    private static void WriteScripts(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var script in InfraScriptLocator.RequiredScripts)
            File.WriteAllText(Path.Combine(directory, script), "SELECT 1;");
    }
}
