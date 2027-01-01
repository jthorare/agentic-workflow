namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Which orphans of a launch are the agent's own commands (issue 6289): a shell, or a program that runs a build, a test or a script.
/// An editor, an app, a tmux server or a daemon (Gradle, ollama, an ssh agent) that an agent happened to start first carries the launch id
/// too, and a person or other sessions use it. So the list names what is ended, and anything unknown is left.
/// </summary>
internal static class CommandWork
{
    private static readonly HashSet<string> _programs = new(StringComparer.Ordinal)
    {
        "sh", "bash", "zsh", "dash", "nohup", "timeout", "make",   // a person's login shell shows as '-zsh', so it is not one of these
        "dotnet", "MSBuild", "node", "npm", "npx", "pnpm", "yarn", "bun", "python", "python3", "Python", "perl", "ruby", "cargo", "rustc", "go", "swift", "xcodebuild",
    };

    internal static bool Is(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var words = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0
            && _programs.Contains(SharedServers.Named(words[0]))
            && !Shared(Script(words))
            && !SharedServers.Is(commandLine);
    }

    /// <summary>Whether this is systemd, whose user manager becomes the parent of a user's orphans on Linux: being under it says nothing about who started a command.</summary>
    internal static bool TakesOrphans(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        return string.Equals(SharedServers.Named(commandLine.Split(' ', 2)[0]), "systemd", StringComparison.Ordinal);
    }

    // A build tool's daemon that runs in node, python or dotnet, or the model proxy that every 'aw-headroom' uses.
    private static bool Shared(string script) =>
        script.Contains("daemon", StringComparison.OrdinalIgnoreCase) || string.Equals(SharedServers.Named(script), "headroom", StringComparison.Ordinal);

    // What the program runs: the first word after it that is no switch and not dotnet's 'exec'.
    private static string Script(string[] words) =>
        words.Skip(1).FirstOrDefault(static word => word[0] != '-' && !string.Equals(word, "exec", StringComparison.Ordinal)) ?? string.Empty;
}
