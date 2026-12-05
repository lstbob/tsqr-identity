using Reqnroll;

namespace TSQR.Identity.E2E.Steps;

[Binding]
public sealed class DockerfileSteps
{
    private List<string> instructions = [];
    private List<string> build = [];
    private List<string> runtime = [];
    private int avatarsRunIndex = -1;

    [Given("the Dockerfile of the identity service")]
    public void GivenTheDockerfileOfTheIdentityService() =>
        instructions = File.ReadAllLines(DockerfilePath())
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();

    [When("I read the runtime stage")]
    public void WhenIReadTheRuntimeStage() => SplitStages();

    [When("I read the build stage")]
    public void WhenIReadTheBuildStage() => SplitStages();

    [Then("the last USER instruction is {string}")]
    public void ThenTheLastUserInstructionIs(string expected)
    {
        var users = runtime.Where(IsUserInstruction).ToList();
        Assert.NotEmpty(users);
        Assert.Equal(expected, users[^1]);
    }

    [Then("the USER instruction comes before the ENTRYPOINT instruction")]
    public void ThenTheUserInstructionComesBeforeTheEntrypoint()
    {
        var userIndex = IndexOfUser();
        var entrypointIndex = runtime.FindIndex(line => StartsWithKeyword(line, "ENTRYPOINT"));
        Assert.True(userIndex >= 0, "The runtime stage has no USER instruction.");
        Assert.True(entrypointIndex > userIndex, "The USER instruction does not come before the ENTRYPOINT instruction.");
    }

    [Then("the build stage has no USER instruction")]
    public void ThenTheBuildStageHasNoUserInstruction()
    {
        Assert.NotEmpty(build);
        Assert.DoesNotContain(build, IsUserInstruction);
    }

    [Then("a RUN instruction creates {string} and runs {string} on it")]
    public void ThenARunInstructionCreatesAndRunsOnIt(string path, string command)
    {
        avatarsRunIndex = runtime.FindIndex(line =>
            StartsWithKeyword(line, "RUN")
            && line.Contains(path, StringComparison.Ordinal)
            && line.Contains(command, StringComparison.Ordinal));
        Assert.True(avatarsRunIndex >= 0, $"The runtime stage has no RUN instruction that creates \"{path}\" and runs \"{command}\" on it.");
    }

    [Then("that RUN instruction comes before the USER instruction")]
    public void ThenThatRunInstructionComesBeforeTheUserInstruction()
    {
        var userIndex = IndexOfUser();
        Assert.True(avatarsRunIndex >= 0, "No RUN instruction was found in an earlier step.");
        Assert.True(userIndex >= 0, "The runtime stage has no USER instruction.");
        Assert.True(avatarsRunIndex < userIndex, "The RUN instruction does not come before the USER instruction.");
    }

    [Then("the apt-get instruction comes before the USER instruction")]
    public void ThenTheAptGetInstructionComesBeforeTheUserInstruction()
    {
        var userIndex = IndexOfUser();
        var aptIndex = runtime.FindIndex(line => StartsWithKeyword(line, "RUN") && line.Contains("apt-get", StringComparison.Ordinal));
        Assert.True(aptIndex >= 0, "The runtime stage has no apt-get instruction.");
        Assert.True(userIndex >= 0, "The runtime stage has no USER instruction.");
        Assert.True(aptIndex < userIndex, "The apt-get instruction does not come before the USER instruction.");
    }

    private void SplitStages()
    {
        var runtimeFrom = instructions.FindIndex(line =>
            StartsWithKeyword(line, "FROM") && line.EndsWith(" AS runtime", StringComparison.OrdinalIgnoreCase));
        Assert.True(runtimeFrom >= 0, "The Dockerfile has no runtime stage (FROM ... AS runtime).");

        build = instructions[..runtimeFrom];
        runtime = instructions[runtimeFrom..];
    }

    private int IndexOfUser() => runtime.FindIndex(IsUserInstruction);

    private static bool IsUserInstruction(string line) => StartsWithKeyword(line, "USER");

    private static bool StartsWithKeyword(string line, string keyword) =>
        line.StartsWith(keyword + " ", StringComparison.OrdinalIgnoreCase);

    private static string DockerfilePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "Dockerfile");
            if (File.Exists(Path.Combine(directory.FullName, "TSQR.Identity.slnx")) && File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"The Dockerfile was not found next to TSQR.Identity.slnx above {AppContext.BaseDirectory}.");
    }
}
