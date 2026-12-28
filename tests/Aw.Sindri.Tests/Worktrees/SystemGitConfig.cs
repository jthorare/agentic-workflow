namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Runs something while git reads a system config of the test's own. The variables are the whole process's: callers are in the <see cref="ProcessEnvironment"/> collection.</summary>
internal static class SystemGitConfig
{
    private const string SystemConfig = "GIT_CONFIG_SYSTEM";
    private const string OtherOwner = "GIT_TEST_ASSUME_DIFFERENT_OWNER";

    /// <summary>Writes <paramref name="config"/> into <paramref name="folder"/>, runs <paramref name="act"/> under it and puts the variables back.</summary>
    /// <param name="folder">Where the config file goes.</param>
    /// <param name="config">The config's text.</param>
    /// <param name="act">What runs under it.</param>
    /// <param name="otherOwner">Git takes every repo for another user's.</param>
    internal static async Task Under(string folder, string config, Func<Task> act, bool otherOwner = false)
    {
        var system = Path.Combine(folder, "system.gitconfig");
        await File.WriteAllTextAsync(system, config, TestContext.Current.CancellationToken);
        var (systemBefore, ownerBefore) = (Environment.GetEnvironmentVariable(SystemConfig), Environment.GetEnvironmentVariable(OtherOwner));
        Environment.SetEnvironmentVariable(SystemConfig, system);
        Environment.SetEnvironmentVariable(OtherOwner, otherOwner ? "1" : null);
        try
        {
            await act();
        }
        finally
        {
            Environment.SetEnvironmentVariable(SystemConfig, systemBefore);
            Environment.SetEnvironmentVariable(OtherOwner, ownerBefore);
        }
    }
}
