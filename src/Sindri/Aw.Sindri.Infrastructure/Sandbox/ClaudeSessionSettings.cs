using System.Text;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>
/// The 'settings.json' a sandboxed Claude Code session reads from its config directory (#4650): the owner's file without the hooks the plan drops
/// (<see cref="DroppedHooks"/>), written as a per-launch 0600 copy. The owner's own file is never bound into the session.
/// </summary>
internal static class ClaudeSessionSettings
{
    /// <summary>The file's name in an agent home and in the session's config directory.</summary>
    internal const string FileName = "settings.json";

    /// <summary>
    /// Writes the filtered copy of <paramref name="claudeHome"/>'s settings into <paramref name="directory"/>. A home without the file gets none.
    /// A file that is not JSON is not copied at all, like '.claude.json': the CLI skips such a file too, and nothing unfiltered reaches the session.
    /// </summary>
    internal static void Write(string claudeHome, string directory)
    {
        var owner = claudeHome + "/" + FileName;
        if (File.Exists(owner) && DroppedHooks.WithoutDroppedHooks(File.ReadAllText(owner)) is { } kept)
        {
            OwnerOnly.WriteAtomically(directory + "/" + FileName, Encoding.UTF8.GetBytes(kept));
        }
    }
}
