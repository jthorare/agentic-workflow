namespace Aw.Sindri.Host.Executor;

/// <summary>
/// Where doctor finds the Executor gateway (docs/csharp/executor.md). It is turned on while <see cref="MarkerPath"/> exists, which
/// scripts/install-executor.sh writes with the version it installed, and removes.
/// </summary>
/// <param name="Home">The Sindri home.</param>
/// <param name="DataDir">Executor's own data folder.</param>
internal sealed record ExecutorSettings(string Home, string DataDir)
{
    internal string MarkerPath => Path.Combine(Home, "executor", "enabled");

    /// <summary>The file Executor writes while its server runs. It also holds a password, so only its address is ever read.</summary>
    internal string RegistrationPath => Path.Combine(DataDir, "server.json");

    /// <summary>Executor's own rule for its data folder: EXECUTOR_DATA_DIR, else ~/.executor/v2/cli.</summary>
    internal static string DataDirOf(Func<string, string?> environment) =>
        environment("EXECUTOR_DATA_DIR") is { Length: > 0 } named
            ? named
            : Path.Combine(environment("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".executor", "v2", "cli");
}
