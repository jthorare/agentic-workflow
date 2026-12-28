using System.Text;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>
/// The hook files a sandboxed session reads from its config directory, without the hooks the plan drops (<see cref="DroppedHooks"/>; #4650, #4712): Claude Code's 'settings.json'
/// and Codex's 'hooks.json', which share one hooks shape. The owner-copy source writes a per-launch 0600 copy and never binds the owner's own file; the separate-login source
/// rewrites the agent home's file in place, since that home is Sindri's own and is bound read-write.
/// </summary>
internal static class SessionHookFiles
{
    /// <summary>Claude Code's settings file in an agent home and in the session's config directory.</summary>
    internal const string ClaudeFile = "settings.json";

    /// <summary>Codex's user-level hooks file in an agent home and in the session's config directory.</summary>
    internal const string CodexFile = "hooks.json";

    /// <summary>
    /// Writes the filtered copy of <paramref name="home"/>'s <paramref name="fileName"/> into <paramref name="directory"/>. A home without the file gets none.
    /// A file that is not JSON is not copied at all, like '.claude.json': the CLI skips such a file too, and nothing unfiltered reaches the session.
    /// </summary>
    internal static void Write(string home, string directory, string fileName)
    {
        var owner = home + "/" + fileName;
        if (File.Exists(owner) && DroppedHooks.WithoutDroppedHooks(File.ReadAllText(owner)) is { } kept)
        {
            OwnerOnly.WriteAtomically(directory + "/" + fileName, Encoding.UTF8.GetBytes(kept));
        }
    }

    /// <summary>The real path of an executable file, following links; null when there is none.</summary>
    internal static string? Executable(string path)
    {
        try
        {
            var file = new FileInfo(path);
            var real = file.LinkTarget is null ? file : file.ResolveLinkTarget(returnFinalTarget: true) as FileInfo;
            const UnixFileMode Run = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return real is { Exists: true } && (OperatingSystem.IsWindows() || (real.UnixFileMode & Run) != UnixFileMode.None) ? real.FullName : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The home's read-only entries without the one that would bind the home's own <paramref name="fileName"/> over the filtered copy.</summary>
    internal static IEnumerable<LoginMount> Except(IEnumerable<LoginMount> mounts, string config, string fileName) =>
        mounts.Where(m => !string.Equals(m.SandboxPath, config + "/" + fileName, StringComparison.Ordinal));

    /// <summary>
    /// Takes the dropped hooks out of <paramref name="home"/>'s <paramref name="fileName"/> in place. A file with none is not touched, so its comments stay;
    /// a filtered file is written without them. A home without the file is fine.
    /// </summary>
    /// <returns>False when the file is there but is not JSON, so the caller refuses the launch instead of handing it over unfiltered.</returns>
    internal static bool FilterInPlace(string home, string fileName)
    {
        var path = home + "/" + fileName;
        if (!File.Exists(path))
        {
            return true;
        }

        var text = File.ReadAllText(path);
        if (DroppedHooks.WithoutDroppedHooks(text) is not { } kept)
        {
            return false;
        }

        if (!ReferenceEquals(kept, text))
        {
            OwnerOnly.WriteAtomically(path, Encoding.UTF8.GetBytes(kept));
        }

        return true;
    }
}
