namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// What an operating system writes or holds open in a folder it shows, which is not a lane using a worktree (#4515): the one list the
/// change trigger (file names) and the occupant rule (programs) both read, so the next one is a one-line add.
/// </summary>
public static class OsMetadata
{
    private static readonly string[] _fileNames = [".DS_Store"];
    private static readonly string[] _fileBrowsers = ["Finder"];

    /// <summary>Whether a file or folder name is OS metadata (macOS Finder's .DS_Store).</summary>
    /// <param name="name">The entry's name, no path.</param>
    /// <returns>True when its time must not count as a change.</returns>
    public static bool IsFileName(string name) => _fileNames.Contains(name, StringComparer.Ordinal);

    /// <summary>Whether a process command line is an OS file browser (macOS Finder), whose open handles are not work in the tree.</summary>
    /// <param name="command">The command line: the program path first, then its arguments.</param>
    /// <returns>True when the program's file name is a listed browser.</returns>
    public static bool IsFileBrowser(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var trimmed = command.TrimStart();
        var space = trimmed.IndexOf(' ', StringComparison.Ordinal);
        var program = space < 0 ? trimmed : trimmed[..space];
        var name = program[(program.LastIndexOf('/') + 1)..];
        return _fileBrowsers.Contains(name, StringComparer.Ordinal);
    }
}
