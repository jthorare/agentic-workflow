using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>Reads the Linux box for the plan builder (Core reads no environment): home, state directory, the installed C# build, uid, RAM, cores, the environment and the other homes.</summary>
internal static class BoxHostFacts
{
    /// <summary>Reads the facts from the box.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="sindriHome">The real AW_SINDRI_HOME.</param>
    /// <param name="machine">The machine's memory and cores (the one source doctor and the scope limits share).</param>
    /// <returns>The facts.</returns>
    internal static SandboxHostFacts Read(Func<string, string?> environment, string sindriHome, ISandboxMachine machine)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(machine);
        var home = environment("HOME") is { Length: > 0 } configured ? configured : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var state = StateDir(environment, home);
        return new SandboxHostFacts(home, state, sindriHome, CsBinDir(state), OwnUid.Read(), machine.RamBytes, machine.Cores, IsMacOs: OperatingSystem.IsMacOS(), ProcessEnvironment(), OtherHomes(Path.GetDirectoryName(home) ?? "/home", home), BinaryLinks: AgentBinaryLinks(environment("PATH") ?? string.Empty))
        {
            DirectoryEntries = EntriesOf,
            ProfilePath = ProfilePath(environment, sindriHome),
            ToolkitDir = ToolkitDir(environment, state),
        };
    }

    /// <summary>Resolves the toolkit checkout: AW_TOOLKIT, else &lt;stateDir&gt;/toolkit (following symlinks so Seatbelt and Bubblewrap bind the real path).</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="stateDir">AW_STATE_DIR.</param>
    /// <returns>The resolved absolute directory when it exists and contains a 'skills' folder, else null.</returns>
    internal static string? ToolkitDir(Func<string, string?> environment, string stateDir)
    {
        var candidate = environment("AW_TOOLKIT") is { Length: > 0 } configured ? configured : Path.Combine(stateDir, "toolkit");
        try
        {
            var info = new DirectoryInfo(Path.GetFullPath(candidate));
            var target = info.ResolveLinkTarget(returnFinalTarget: true) as DirectoryInfo ?? info;
            return target.Exists && Directory.Exists(Path.Combine(target.FullName, "skills")) ? target.FullName.TrimEnd('/') : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Gets the live profile file as SettingsFromEnvironment does: AW_SINDRI_PROFILE, else &lt;home&gt;/profile/profile.yaml.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="sindriHome">The real AW_SINDRI_HOME.</param>
    /// <returns>The absolute path, or null when its folder doesn't exist (bwrap fails on a bind whose source is missing, so the launch binds nothing and sets no variable).</returns>
    internal static string? ProfilePath(Func<string, string?> environment, string sindriHome)
    {
        var path = Path.GetFullPath(environment("AW_SINDRI_PROFILE") is { Length: > 0 } explicitProfile ? explicitProfile : Path.Combine(sindriHome, "profile", "profile.yaml"));
        return Directory.Exists(Path.GetDirectoryName(path)) ? path : null;
    }

    /// <summary>Lists a directory's entry names, sorted; empty when it is missing or can't be read.</summary>
    /// <param name="directory">The directory.</param>
    /// <returns>The names.</returns>
    internal static IReadOnlyList<string> EntriesOf(string directory)
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(directory).Select(e => Path.GetFileName(e)).Order(StringComparer.Ordinal)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Gets AW_STATE_DIR, or ~/.agentic-workflow.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="home">The owner's home.</param>
    /// <returns>The directory.</returns>
    internal static string StateDir(Func<string, string?> environment, string home) =>
        environment("AW_STATE_DIR") is { Length: > 0 } state ? state : Path.Combine(home, ".agentic-workflow");

    /// <summary>Resolves bin/cs/current to its stamp directory under the state directory.</summary>
    /// <param name="stateDir">AW_STATE_DIR.</param>
    /// <returns>'&lt;state&gt;/bin/cs/&lt;stamp&gt;', or empty when none is installed.</returns>
    internal static string CsBinDir(string stateDir)
    {
        var current = new DirectoryInfo(Path.Combine(stateDir, "bin", "cs", "current"));
        return current.Exists && current.ResolveLinkTarget(returnFinalTarget: true) is { Exists: true } target ? Path.Combine(stateDir, "bin", "cs", target.Name) : string.Empty;
    }

    /// <summary>Finds the other users' homes beside the owner's.</summary>
    /// <param name="homesRoot">The directory that holds the homes (the owner's home's parent).</param>
    /// <param name="ownHome">The owner's home.</param>
    /// <returns>The other homes, sorted.</returns>
    internal static IReadOnlyList<string> OtherHomes(string homesRoot, string ownHome)
    {
        if (!Directory.Exists(homesRoot))
        {
            return [];
        }

        return [.. Directory.EnumerateDirectories(homesRoot).Where(d => !string.Equals(d, ownHome, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    /// <summary>Resolves each agent binary on PATH that is a symlink to its real path (#2149).</summary>
    /// <param name="path">The PATH value.</param>
    /// <returns>The PATH entry's file mapped to its real path, for the links only.</returns>
    internal static IReadOnlyDictionary<string, string> AgentBinaryLinks(string path)
    {
        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in new[] { "claude", "codex" })
        {
            foreach (var dir in path.Split(':', StringSplitOptions.RemoveEmptyEntries).Where(d => d[0] == '/'))
            {
                var file = new FileInfo(Path.Combine(dir, name));
                if (!file.Exists)
                {
                    continue;
                }

                if (file.LinkTarget is not null && file.ResolveLinkTarget(returnFinalTarget: true) is { Exists: true } real)
                {
                    links[file.FullName] = real.FullName;
                }

                break;
            }
        }

        return links;
    }

    private static Dictionary<string, string> ProcessEnvironment()
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value)
            {
                all[key] = value;
            }
        }

        return all;
    }
}
