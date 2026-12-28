using Npgsql;
using Testcontainers.PostgreSql;

namespace TSQR.Identity.IntegrationTests;

public sealed class IdentityDatabaseFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    public string ConnectionString { get; private set; } = string.Empty;

    public IdentityApiFactory Api { get; private set; } = null!;

    public DbProbe Db { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var infraDirectory = InfraScriptLocator.Locate();

        var builder = new PostgreSqlBuilder("postgres:16")
            .WithDatabase("tsqr_identity")
            .WithUsername("postgres")
            .WithPassword("postgres");

        foreach (var script in InfraScriptLocator.RequiredScripts)
        {
            builder = builder.WithResourceMapping(
                new FileInfo(Path.Combine(infraDirectory, script)),
                new FileInfo($"/docker-entrypoint-initdb.d/{script}"));
        }

        _container = builder.Build();
        await _container.StartAsync();

        ConnectionString = _container.GetConnectionString();
        await WaitForSeedAsync();
        await ApplyMigrationsAsync(infraDirectory);

        Db = new DbProbe(ConnectionString);
        Api = new IdentityApiFactory(ConnectionString);
    }

    public async Task DisposeAsync()
    {
        if (Api is not null)
            await Api.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    private async Task ApplyMigrationsAsync(string infraDirectory)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using (var journal = new NpgsqlCommand(
            "CREATE TABLE IF NOT EXISTS \"_SchemaVersions\" (scriptname TEXT PRIMARY KEY)", connection))
            await journal.ExecuteNonQueryAsync();

        foreach (var migration in InfraScriptLocator.FindMigrations(infraDirectory))
        {
            await using var command = new NpgsqlCommand(await File.ReadAllTextAsync(migration), connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task WaitForSeedAsync()
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                await using var connection = new NpgsqlConnection(ConnectionString);
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand(
                    "SELECT 1 FROM roles WHERE NormalizedName = 'ADMIN'", connection);
                if (await command.ExecuteScalarAsync() is not null)
                    return;
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
            {
                last = ex;
            }

            await Task.Delay(500);
        }

        throw new InvalidOperationException("The identity init scripts did not finish.", last);
    }
}
