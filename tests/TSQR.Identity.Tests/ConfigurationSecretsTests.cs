using System.Text.Json;
using System.Text.RegularExpressions;

namespace TSQR.Identity.Tests;

public sealed class ConfigurationSecretsTests
{
    private const string BurnedIdentityJwtKey = "ThisIsASecretKeyForTsqrIdentity";

    private static readonly Regex PasswordAssignment = new(@"(?i)\b(password|pwd)\s*=");

    private static readonly Lazy<string> RepositoryRootPath = new(FindRepositoryRoot);

    private static string RepositoryRoot => RepositoryRootPath.Value;

    private static string SourceRoot => Path.Combine(RepositoryRoot, "src");

    [Fact]
    public void No_appsettings_file_under_src_defines_a_jwt_symmetric_key()
    {
        var files = AppSettingsFiles();
        Assert.NotEmpty(files);

        var offenders = files
            .SelectMany(file => ConfigurationEntries(file).Select(entry => (file, entry.Path)))
            .Where(item => string.Equals(item.Path, "Jwt:Key", StringComparison.OrdinalIgnoreCase))
            .Select(item => Path.GetRelativePath(RepositoryRoot, item.file))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void No_appsettings_file_under_src_contains_a_database_password()
    {
        var files = AppSettingsFiles();
        Assert.NotEmpty(files);

        var offenders = files
            .SelectMany(file => ConfigurationEntries(file).Select(entry => (file, entry.Path, entry.Value)))
            .Where(item => item.Path.StartsWith("ConnectionStrings:", StringComparison.OrdinalIgnoreCase))
            .Where(item => item.Value is not null && PasswordAssignment.IsMatch(item.Value))
            .Select(item => $"{Path.GetRelativePath(RepositoryRoot, item.file)} ({item.Path})")
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void No_appsettings_file_under_src_has_an_autheo_section_or_a_service_credential()
    {
        var files = AppSettingsFiles();
        Assert.NotEmpty(files);

        var offenders = files
            .SelectMany(file => ConfigurationEntries(file).Select(entry => (file, entry.Path)))
            .Where(item => item.Path.Split(':').Any(segment =>
                segment.Equals("Autheo", StringComparison.OrdinalIgnoreCase)
                || segment.Equals("ServiceCredential", StringComparison.OrdinalIgnoreCase)))
            .Select(item => $"{Path.GetRelativePath(RepositoryRoot, item.file)} ({item.Path})")
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_burned_identity_jwt_key_does_not_appear_under_src()
    {
        var files = SourceFiles().ToList();
        Assert.NotEmpty(files);

        var offenders = files
            .Where(file => File.ReadAllText(file).Contains(BurnedIdentityJwtKey, StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(RepositoryRoot, file))
            .ToList();

        Assert.Empty(offenders);
    }

    private static List<string> AppSettingsFiles() =>
        SourceFiles()
            .Where(file =>
            {
                var name = Path.GetFileName(file);
                return name.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
                       && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(SourceRoot, "*", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file));

    private static bool IsBuildOutput(string file)
    {
        var relative = Path.GetRelativePath(SourceRoot, file);
        var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments.Any(segment => segment is "bin" or "obj");
    }

    private static List<(string Path, string? Value)> ConfigurationEntries(string file)
    {
        var options = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        using var document = JsonDocument.Parse(File.ReadAllText(file), options);
        var entries = new List<(string Path, string? Value)>();
        Collect(document.RootElement, prefix: null, entries);
        return entries;
    }

    private static void Collect(JsonElement element, string? prefix, List<(string Path, string? Value)> entries)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var path = Join(prefix, property.Name);
                    entries.Add((path, ScalarValue(property.Value)));
                    Collect(property.Value, path, entries);
                }
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    var path = Join(prefix, index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    entries.Add((path, ScalarValue(item)));
                    Collect(item, path, entries);
                    index++;
                }
                break;
        }
    }

    private static string? ScalarValue(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object or JsonValueKind.Array => null,
            JsonValueKind.String => element.GetString(),
            _ => element.GetRawText(),
        };

    private static string Join(string? prefix, string name) =>
        prefix is null ? name : $"{prefix}:{name}";

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TSQR.Identity.slnx")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"TSQR.Identity.slnx was not found above {AppContext.BaseDirectory}.");
    }
}
