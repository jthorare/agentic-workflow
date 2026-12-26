#pragma warning disable MA0182 // see TerminalViewViewModel.cs
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): giving the agent a file (issue 6083). The path is pasted with no Enter, so the person can add words.</summary>
internal sealed partial class TerminalViewViewModel
{
    // why: the same number as the server's; the Ui references no server project. Checked here so a large file is never read or sent
    private const long MaxFileBytes = 20 * 1024 * 1024;

    private long? _attaching;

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

    /// <summary>Sends the files and pastes their paths into the terminal. All or none: one file that is refused types nothing.</summary>
    /// <param name="files">The files, in order.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>When done.</returns>
    internal async Task Attach(IReadOnlyList<TerminalFile> files, CancellationToken cancellationToken)
    {
        var version = TargetVersion;
        if (files.Count == 0 || Uploads is not { } uploads || IsReadOnly || _attaching == version)
        {
            return;
        }

        if (files.Any(static f => f.Length > MaxFileBytes))
        {
            AttachLine = Labels.TerminalFileTooBig;
            return;
        }

        _attaching = version;
        AttachLine = Labels.TerminalFileSending;
        try
        {
            var line = await Send(files, uploads, version, cancellationToken).ConfigureAwait(true);
            if (version == TargetVersion)
            {
                AttachLine = line;
            }
        }
        finally
        {
            if (_attaching == version)
            {
                _attaching = null;
            }
        }
    }

    // The line that stays: empty when the paths went into the terminal. Nothing is typed into a pane that shows another session by then.
    private async Task<string> Send(IReadOnlyList<TerminalFile> files, TerminalUploads uploads, long version, CancellationToken cancellationToken)
    {
        var paths = new List<string>(files.Count);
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

            paths.Add(path);
        }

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
        if (_attaching != TargetVersion)
        {
            AttachLine = string.Empty;
        }
    }
}
