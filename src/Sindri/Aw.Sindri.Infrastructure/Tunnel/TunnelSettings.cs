namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>Where the tunnel client's files are.</summary>
/// <param name="HostsDirectory">'&lt;sindri home&gt;/remote/hosts': one owner-only folder per host.</param>
/// <param name="SshConfig">The ssh config ssh is told to read ('-F') and suggestions come from; null for the person's own (~/.ssh/config, which ssh finds itself).</param>
/// <param name="UserSshDirectory">The person's '~/.ssh', where relative Include paths start.</param>
internal sealed record TunnelSettings(string HostsDirectory, string? SshConfig, string UserSshDirectory)
{
    /// <summary>The variable that names another ssh config file (a second config, or a scratch one in a test).</summary>
    internal const string ConfigVariable = "AW_SINDRI_SSH_CONFIG";

    /// <summary>Reads the settings.</summary>
    /// <param name="settings">The Sindri home.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The settings.</returns>
    internal static TunnelSettings Read(SindriSettings settings, Func<string, string?> environment) => new(
        Path.Combine(settings.Home, "remote", "hosts"),
        ConfigFile(environment),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh"));

    /// <summary>The ssh config file the environment names, for 'ssh -G' and for the link's own ssh.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The file, or null for the person's own config.</returns>
    internal static string? ConfigFile(Func<string, string?> environment) => environment(ConfigVariable) is { Length: > 0 } config ? Path.GetFullPath(config) : null;

    /// <summary>The config file suggestions are read from.</summary>
    internal string ConfigPath => SshConfig ?? Path.Combine(UserSshDirectory, "config");
}
