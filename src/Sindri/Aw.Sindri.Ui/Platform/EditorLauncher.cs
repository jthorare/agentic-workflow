using System.ComponentModel;
using System.Diagnostics;

namespace Aw.Sindri.Ui.Platform;

/// <summary>A launcher that opens a file in the configured editor (#3715) and hands everything else, and any file no editor took, to the launcher it wraps.
/// A terminal editor (vim, nano, emacs -nw) is never started: the app has no terminal for it, so the next setting is tried (#4190), then the system default (#3836).</summary>
/// <param name="inner">The OS default launcher.</param>
/// <param name="environment">Reads the editor settings at each request.</param>
/// <param name="start">Starts an argv list with no shell; true when the process started.</param>
internal sealed class EditorLauncher(ILauncher inner, Func<EditorEnvironment> environment, Func<IReadOnlyList<string>, bool> start)
    : ILauncher, IFolderLauncher, IFileRevealer
{
    /// <summary>The launcher of the running app: the editor from this process's environment, started directly.</summary>
    /// <param name="inner">The OS default launcher.</param>
    /// <returns>The launcher.</returns>
    internal static EditorLauncher OfProcess(ILauncher inner) => new(inner, EditorEnvironment.Read, StartDetached);

    public Task<bool> OpenUri(Uri uri, CancellationToken cancellationToken) => inner.OpenUri(uri, cancellationToken);

    public Task<bool> OpenFolder(string path) =>
        inner is IFolderLauncher folders ? folders.OpenFolder(path) : Task.FromResult(false);

    public Task<bool> Reveal(string path) =>
        !Path.IsPathRooted(path) || !File.Exists(path) ? Task.FromResult(false)
        : OperatingSystem.IsMacOS() ? Task.FromResult(start(["/usr/bin/open", "-R", path]))
        : OpenFolder(Path.GetDirectoryName(path) ?? path);

    public bool FileExists(string path) => inner.FileExists(path);

    public Task<bool> OpenFile(string path, CancellationToken cancellationToken)
    {
        var editor = Path.IsPathRooted(path) && File.Exists(path) ? EditorCommand.Candidates(environment()).FirstOrDefault(static c => !EditorCommand.IsTerminal(c)) : null;
        if (editor is { } argv && start([.. argv, path]))
        {
            return Task.FromResult(true);
        }

        return inner.OpenFile(path, cancellationToken);   // no editor set, only terminal editors (no terminal to draw in, #3836), or it would not start: the system's app for the file
    }

    // The argv list goes to the OS as separate arguments (no shell reads it); the editor runs on its own and is not waited for.
    private static bool StartDetached(IReadOnlyList<string> argv)
    {
        var info = new ProcessStartInfo(argv[0]) { UseShellExecute = false };
        foreach (var argument in argv.Skip(1))
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
