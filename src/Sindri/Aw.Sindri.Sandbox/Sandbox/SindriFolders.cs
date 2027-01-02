namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>The two folders the launch and sandbox adapters keep their files in, read from the environment by the rules Aw.Sindri.Infrastructure's own settings follow.</summary>
/// <param name="Home">Sindri's state directory: AW_SINDRI_HOME, else 'sindri-app' in the state root.</param>
/// <param name="StateDirectory">The state root: AW_STATE_DIR, else ~/.agentic-workflow.</param>
internal sealed record SindriFolders(string Home, string StateDirectory)
{
    /// <summary>The control plane's endpoint record.</summary>
    internal string EndpointPath => Path.Combine(Home, "control.json");

    /// <summary>Reads the folders.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The folders, as full paths.</returns>
    internal static SindriFolders Read(Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var state = environment("AW_STATE_DIR") is { Length: > 0 } root
            ? root
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agentic-workflow");
        var home = environment("AW_SINDRI_HOME") is { Length: > 0 } configured ? configured : Path.Combine(state, "sindri-app");
        return new SindriFolders(Path.GetFullPath(home), Path.GetFullPath(state));
    }
}
