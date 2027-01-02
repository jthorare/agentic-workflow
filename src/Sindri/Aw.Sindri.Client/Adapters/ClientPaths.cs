namespace Aw.Sindri.Client.Adapters;

/// <summary>The files of a running Sindri that a command line reads.</summary>
/// <param name="Home">Sindri's state directory.</param>
/// <param name="Profile">The live profile file.</param>
/// <param name="StateRoot">The state root, which also holds the heavy-slot cap.</param>
internal sealed record ClientPaths(string Home, string Profile, string StateRoot)
{
    /// <summary>Gets the control plane's endpoint record.</summary>
    public string Endpoint => Path.Combine(Home, "control.json");

    /// <summary>Gets the per-start human token.</summary>
    public string Token => Path.Combine(Home, "auth", "human.token");

    /// <summary>
    /// Reads the paths as the server's own settings do (Infrastructure's SettingsFromEnvironment; ClientFilesParityTests holds the two together): AW_SINDRI_HOME, else
    /// $AW_STATE_DIR/sindri-app, else ~/.agentic-workflow/sindri-app, and AW_SINDRI_PROFILE, else &lt;home&gt;/profile/profile.yaml.
    /// </summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The paths.</returns>
    public static ClientPaths From(Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var root = Given(environment, "AW_STATE_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agentic-workflow");
        var home = Given(environment, "AW_SINDRI_HOME") ?? Path.Combine(root, "sindri-app");
        var profile = Given(environment, "AW_SINDRI_PROFILE") ?? Path.Combine(home, "profile", "profile.yaml");
        return new ClientPaths(Path.GetFullPath(home), Path.GetFullPath(profile), Path.GetFullPath(root));
    }

    private static string? Given(Func<string, string?> environment, string name) => environment(name) is { Length: > 0 } value ? value : null;
}
