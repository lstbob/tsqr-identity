namespace TSQR.Identity.Tests;

public sealed class DockerfileTests
{
    private const string AppUser = "USER $APP_UID";

    private static readonly Lazy<string> RepositoryRootPath = new(FindRepositoryRoot);

    private static string RepositoryRoot => RepositoryRootPath.Value;

    private static string DockerfilePath => Path.Combine(RepositoryRoot, "Dockerfile");

    [Fact]
    public void Runtime_stage_sets_a_non_root_user_before_the_entrypoint()
    {
        var runtime = RuntimeStage();

        var userLines = runtime.Where(IsUserInstruction).ToList();
        Assert.NotEmpty(userLines);
        Assert.Equal(AppUser, userLines[^1]);

        var userIndex = runtime.IndexOf(AppUser);
        var entrypointIndex = runtime.FindIndex(line => StartsWithKeyword(line, "ENTRYPOINT"));
        Assert.True(userIndex >= 0, "The runtime stage has no \"USER $APP_UID\" line.");
        Assert.True(entrypointIndex > userIndex, "The USER line does not come before the ENTRYPOINT line.");
    }

    [Fact]
    public void Runtime_stage_gives_the_avatars_folder_to_the_app_user()
    {
        var runtime = RuntimeStage();

        var avatarsIndex = runtime.FindIndex(line =>
            StartsWithKeyword(line, "RUN")
            && line.Contains("/app/avatars", StringComparison.Ordinal)
            && line.Contains("chown $APP_UID", StringComparison.Ordinal));
        var userIndex = runtime.IndexOf(AppUser);

        Assert.True(avatarsIndex >= 0, "The runtime stage has no RUN line that creates /app/avatars and runs chown $APP_UID on it.");
        Assert.True(userIndex >= 0, "The runtime stage has no \"USER $APP_UID\" line.");
        Assert.True(avatarsIndex < userIndex, "The avatars RUN line does not come before the USER line.");
    }

    [Fact]
    public void Runtime_stage_installs_packages_before_the_user_switch()
    {
        var runtime = RuntimeStage();

        var aptIndex = runtime.FindIndex(line => StartsWithKeyword(line, "RUN") && line.Contains("apt-get", StringComparison.Ordinal));
        var userIndex = runtime.IndexOf(AppUser);

        Assert.True(aptIndex >= 0, "The runtime stage has no apt-get line.");
        Assert.True(userIndex >= 0, "The runtime stage has no \"USER $APP_UID\" line.");
        Assert.True(aptIndex < userIndex, "The apt-get line does not come before the USER line.");
    }

    [Fact]
    public void Build_stage_has_no_user_instruction()
    {
        var build = BuildStage();
        Assert.NotEmpty(build);

        Assert.DoesNotContain(build, IsUserInstruction);
    }

    private static List<string> RuntimeStage() => StagesSplitAtRuntime().Runtime;

    private static List<string> BuildStage() => StagesSplitAtRuntime().Build;

    private static (List<string> Build, List<string> Runtime) StagesSplitAtRuntime()
    {
        var instructions = File.ReadAllLines(DockerfilePath)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();

        var runtimeFrom = instructions.FindIndex(line =>
            StartsWithKeyword(line, "FROM") && line.EndsWith(" AS runtime", StringComparison.OrdinalIgnoreCase));
        Assert.True(runtimeFrom >= 0, "The Dockerfile has no runtime stage (FROM ... AS runtime).");

        return (instructions[..runtimeFrom], instructions[runtimeFrom..]);
    }

    private static bool IsUserInstruction(string line) => StartsWithKeyword(line, "USER");

    private static bool StartsWithKeyword(string line, string keyword) =>
        line.StartsWith(keyword + " ", StringComparison.OrdinalIgnoreCase);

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
