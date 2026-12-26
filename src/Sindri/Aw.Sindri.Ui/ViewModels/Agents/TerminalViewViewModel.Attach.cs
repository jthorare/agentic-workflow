#pragma warning disable MA0182 // see TerminalViewViewModel.cs
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): giving the agent a file (issue 6083). The path is pasted with no Enter, so the person can add words.</summary>
internal sealed partial class TerminalViewViewModel
{
    // why: the same number as the server's; the Ui references no server project. Checked here so a large file is never read or sent
    private const long MaxFileBytes = 20 * 1024 * 1024;

    // why: a second paste while a file goes out waits its turn, so both paths land, in the order they were pasted
    private (long Version, int Left, Task Last) _attaching = (-1, 0, Task.CompletedTask);

    /// <summary>How the open socket takes a file; null before a socket, or with a connector that can't send one.</summary>
    internal TerminalUploads? Uploads { get; set; }

    /// <summary>The line over the pane while a file goes out, and why one didn't; empty otherwise.</summary>
    public string AttachLine
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasAttachLine));
        }
    } = string.Empty;

    /// <summary>True when there is a line to show.</summary>
    public bool HasAttachLine => AttachLine.Length > 0;

    /// <summary>The names of the files Sindri did not type, for the person to paste; empty when there is none.</summary>
    public string HeldLine
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasHeldLine));
        }
    } = string.Empty;

    /// <summary>The held paths alone, as Copy puts them on the clipboard.</summary>
    internal string HeldPaths => Target is { } shown && _held.TryGetValue(shown.Key, out var paths) ? string.Join(' ', paths) : string.Empty;

    /// <summary>True when a path waits for the person.</summary>
    public bool HasHeldLine => HeldLine.Length > 0;

    // why: the person pastes these by hand after answering, so keys and later files must not take them away
    private readonly Dictionary<string, List<string>> _held = new(StringComparer.Ordinal);

    /// <summary>The person is done with the held paths of the session shown.</summary>
    internal void ForgetHeld()
    {
        if (Target is { } shown)
        {
            _ = _held.Remove(shown.Key);
        }

        HeldLine = string.Empty;
    }

    // why: each session has its own paths: another one's must not show, and they are there again on the way back
    private void ShowHeld() =>
        HeldLine = Target is { } shown && _held.TryGetValue(shown.Key, out var paths) ? Labels.TerminalFileHeld + string.Join(' ', paths.Select(ShortName)) : string.Empty;

    // why: not Path.GetFileName: a path from a Sindri on Windows has backslashes, which this computer doesn't split on
    private static string ShortName(string path) => path.Trim('"') is var bare ? bare[(bare.LastIndexOfAny(['/', '\\']) + 1)..] : path;

    /// <summary>Says that no agent runs here when the one shown has ended: a paste would otherwise do nothing, with no word.</summary>
    /// <returns>True when it has ended.</returns>
    internal bool SayNoAgent()
    {
        if (State is not (TerminalState.Ended or TerminalState.Gone))
        {
            return false;
        }

        AttachLine = Labels.TerminalFileNoAgent;
        return true;
    }

    /// <summary>Sends the files and pastes their paths into the terminal. All or none: one file that is refused types nothing. A later call waits for the one before it.</summary>
    /// <param name="files">The files, in order.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>When done.</returns>
    internal Task Attach(IReadOnlyList<TerminalFile> files, CancellationToken cancellationToken)
    {
        var version = TargetVersion;
        if (files.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (SayNoAgent())
        {
            return Task.CompletedTask;
        }

        if (Uploads is not { } uploads || IsReadOnly || State != TerminalState.Attached)
        {
            return Refuse(Labels.TerminalFileNoTerminal);
        }

        if (files.Any(static f => f.Length > MaxFileBytes))
        {
            return Refuse(Labels.TerminalFileTooBig);
        }

        return Enqueue(files, uploads, version, cancellationToken);
    }

    // why: the count and the last task are per target, so a switch of session starts a new queue
    private Task Enqueue(IReadOnlyList<TerminalFile> files, TerminalUploads uploads, long version, CancellationToken cancellationToken)
    {
        var (left, before) = _attaching.Version == version ? (_attaching.Left, _attaching.Last) : (0, Task.CompletedTask);
        _attaching = (version, left + 1, Task.CompletedTask);
        AttachLine = Labels.TerminalFileSending;
        var mine = After(before, files, uploads, version, cancellationToken);
        if (_attaching.Version == version && _attaching.Left > 0)
        {
            _attaching.Last = mine;
        }

        return mine;
    }

    private Task Refuse(string line)
    {
        AttachLine = line;
        return Task.CompletedTask;
    }

    private async Task After(Task before, IReadOnlyList<TerminalFile> files, TerminalUploads uploads, long version, CancellationToken cancellationToken)
    {
        // why: the one before reports its own failure to its own caller; this one only waits for it to end
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        var line = string.Empty;
        try
        {
            line = version == TargetVersion ? await Send(files, uploads, version, cancellationToken).ConfigureAwait(true) : string.Empty;
        }
        finally
        {
            Settle(version, line);
        }
    }

    private void Settle(long version, string line)
    {
        if (_attaching.Version == version)
        {
            _attaching.Left--;
        }

        // a line that says why one failed stays when a later one goes through
        if (version == TargetVersion && (line.Length > 0 || (_attaching.Left == 0 && string.Equals(AttachLine, Labels.TerminalFileSending, StringComparison.Ordinal))))
        {
            AttachLine = line;
        }
    }

    // The line that stays: empty when the paths went into the terminal. Nothing is typed into a pane that shows another session by then.
    private async Task<string> Send(IReadOnlyList<TerminalFile> files, TerminalUploads uploads, long version, CancellationToken cancellationToken)
    {
        var session = Target?.Key ?? string.Empty;   // still the one the files were given to: After() looked at the version
        var paths = new List<string>(files.Count);
        var held = false;
        foreach (var file in files)
        {
            byte[] bytes;
            try
            {
                bytes = await file.Read(cancellationToken).ConfigureAwait(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
            {
                return Labels.TerminalFileUnread;
            }

            if (bytes.LongLength > MaxFileBytes)
            {
                return Labels.TerminalFileTooBig;
            }

            var kept = await uploads.Keep(file.Name, bytes, cancellationToken).ConfigureAwait(true);
            if (kept.Path is not { } path)
            {
                return kept.Refusal ?? Labels.TerminalFileUnread;
            }

            held |= kept.Held;
            paths.Add(path.Contains(' ', StringComparison.Ordinal) ? "\"" + path + "\"" : path);   // a home with a space in it must not split the path
        }

        return held ? Hold(session, paths) : await Type(paths, uploads, version, cancellationToken).ConfigureAwait(true);
    }

    // The agent may be asking something: the paths are shown, and typed by the person.
    private string Hold(string session, List<string> paths)
    {
        _held[session] = [.. _held.GetValueOrDefault(session) ?? [], .. paths];
        ShowHeld();
        return string.Empty;
    }

    // The paths go in as one paste, unless the pane moved on.
    private async Task<string> Type(List<string> paths, TerminalUploads uploads, long version, CancellationToken cancellationToken)
    {
        if (version != TargetVersion)
        {
            return string.Empty;
        }

        var fate = await uploads.Paste(string.Join(' ', paths) + " ", cancellationToken).ConfigureAwait(true);
        return fate is TerminalKeyFate.Sent or TerminalKeyFate.Queued ? string.Empty : Labels.TerminalFileNotTyped;
    }

    // A line that is over goes with the next key; one about a file still going out stays.
    private void ForgetAttachLine()
    {
        if (_attaching.Version != TargetVersion || _attaching.Left == 0)
        {
            AttachLine = string.Empty;
        }
    }
}
