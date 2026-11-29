namespace TSQR.Identity.IntegrationTests;

public static class InfraScriptLocator
{
    public const string EnvironmentVariable = "TSQR_DEPLOY_INFRA_DIR";

    public static readonly IReadOnlyList<string> RequiredScripts =
    [
        "05-identity.sql",
        "15-identity-audit.sql",
        "18-identity-schema-hardening.sql",
        "26-identity-role-permissions.sql",
    ];

    public static string Locate(string? configuredDirectory, string repositoryRoot)
    {
        var searched = new List<string>();

        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            var configured = Path.GetFullPath(configuredDirectory);
            searched.Add(configured);
            if (HasAllScripts(configured))
                return configured;
        }

        var parent = Directory.GetParent(Path.GetFullPath(repositoryRoot))?.FullName ?? repositoryRoot;
        var sibling = Path.Combine(parent, "tsqr-deploy", "infra");
        searched.Add(sibling);
        if (HasAllScripts(sibling))
            return sibling;

        throw new InvalidOperationException(
            $"Identity init scripts ({string.Join(", ", RequiredScripts)}) were not found. " +
            $"Searched folders: {string.Join("; ", searched)}. " +
            $"Set {EnvironmentVariable} to the tsqr-deploy infra folder.");
    }

    public static string Locate()
        => Locate(Environment.GetEnvironmentVariable(EnvironmentVariable), RepositoryPaths.Root);

    private static bool HasAllScripts(string directory)
        => Directory.Exists(directory)
           && RequiredScripts.All(script => File.Exists(Path.Combine(directory, script)));
}
