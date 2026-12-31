using System.Buffers;
using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>A session that ended recently (collector spec CU-1): what it was, when it ended, what the agent said last, and the command that resumes it, with Copy.</summary>
internal sealed class EndedSessionViewModel : ObservableObject
{
    // The characters every POSIX shell reads as themselves; a word with any other one is single-quoted.
    private static readonly SearchValues<char> _plain = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_@%+=:,./-");

    private const string ActPrefix = "sindri-";

    private readonly IClipboard _clipboard;
    private readonly TimeProvider _clock;
    private readonly Func<CancellationToken, Task<Result<StepMessageView>>> _readMessage;
    private DateTimeOffset? _endedAt;
    private int _copies;

    internal EndedSessionViewModel(EndedSessionView ended, IClipboard clipboard, TimeProvider clock, Func<CancellationToken, Task<Result<StepMessageView>>> readMessage)
    {
        (_clipboard, _clock, _readMessage) = (clipboard, clock, readMessage);
        Update(ended);
    }

    /// <summary>The key the page's selection uses; distinct from a live row's ref.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>The repository the session worked in; empty when none is served.</summary>
    public string RepoText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The session's ref.</summary>
    public string Ref { get; private set; } = string.Empty;

    /// <summary>The provider and title.</summary>
    public string TitleText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The provider and its dot: the part of the title that a narrow list leaves out.</summary>
    public string ProviderPrefix { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The title without the provider.</summary>
    public string NameText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The status word of a session that ended.</summary>
    public string StatusText { get; } = Labels.EndedStatus;

    /// <summary>"ended 4m ago".</summary>
    public string EndedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The resume command as the row shows it: its arguments joined by spaces (an argument with a sign the shell reads is single-quoted), or "no resume command".</summary>
    public string ResumeText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>
    /// The line Copy puts on the clipboard: "cd &lt;the session's folder&gt; &amp;&amp; &lt;the command&gt;" when the folder is served, because an agent such as Claude Code finds a session
    /// by the folder it ran in (#6565); else the command alone. Empty when there is no resume command.
    /// </summary>
    public string ResumeCommand { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The act id that removes the session's own worktree (issue 7073); empty for a session that New agent did not start, or that ran in the repo's folder.</summary>
    internal string WorktreeAct { get; private set; } = string.Empty;

    /// <summary>True when there is a command to copy.</summary>
    public bool CanCopy => ResumeCommand.Length > 0;

    /// <summary>"Copy", or "Copied" for a moment.</summary>
    public string CopyLabel { get; private set { Set(ref field, value); OnChanged(nameof(CopyName)); } } = Labels.Copy;

    /// <summary>What the agent said last; read when it is asked for (issue 7009).</summary>
    public StepMessageViewModel? LastMessage { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The words of the button that shows it.</summary>
    public string MessageLabel => Labels.StepMessageOpen;
#pragma warning restore CA1822, MA0041

    /// <summary>That button's accessible name.</summary>
    public string MessageName => Labels.StepMessageOpen + ": " + TitleText;

    /// <summary>The Copy button's accessible name.</summary>
    public string CopyName => string.Equals(CopyLabel, Labels.Copied, StringComparison.Ordinal) ? Labels.Copied : Labels.Copy + ": " + Labels.RecentlyEnded + " " + TitleText;

    /// <summary>The row's accessible name.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the row is where the keys act.</summary>
    public bool IsSelected { get; set => Set(ref field, value); }

    /// <summary>Takes a newer serving of the same ended session.</summary>
    /// <param name="ended">The entry as served.</param>
    internal void Update(EndedSessionView ended)
    {
        Ref = ended.Session.Ref;
        Key = "ended/" + ended.Session.Ref;
        var id8 = ShortId.Of(ended.Session.Id);
        ProviderPrefix = ended.Session.ProviderLabel + " · ";
        NameText = ended.Session.Title is { Length: > 0 } title ? title : ended.Session.Repo is { Length: > 0 } repo ? repo + "/" + id8 : id8;
        TitleText = ProviderPrefix + NameText;
        RepoText = ended.Session.Repo is { Length: > 0 } name ? name : Labels.EmptyCell;
        EndedText = Labels.EndedAgo(_clock.GetUtcNow() - ended.EndedAt);
        if (_endedAt != ended.EndedAt)
        {
            (_endedAt, LastMessage) = (ended.EndedAt, new StepMessageViewModel(_readMessage));   // a session that was resumed and ended again has said more
        }

        WorktreeAct = ActOf(ended.Session);
        var command = Command(ended.Resume, ended.Cwd);
        ResumeCommand = command.Length > 0 && ended.Cwd is { Length: > 0 } cwd ? "cd " + Quote(cwd) + " && " + command : command;
        ResumeText = command.Length > 0 ? command : Labels.NoResumeCommand;
        Name = TitleText + ", " + EndedText + ", " + ResumeText;
        OnChanged(nameof(CanCopy));
        OnChanged(nameof(CopyName));
        OnChanged(nameof(MessageName));
    }

    /// <summary>Copies the resume command: "Copied" for 1.5 s.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that ends once the clipboard answered.</returns>
    internal async Task Copy(CancellationToken cancellationToken)
    {
        if (!CanCopy || !await _clipboard.SetText(ResumeCommand, cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        CopyLabel = Labels.Copied;
        _ = Uncopy(++_copies, cancellationToken);
    }

    // "Copied" shows for a moment, then the label rests; the copy itself has already finished.
    private async Task Uncopy(int copy, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(ControlViewModel.CopiedFor, _clock, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (copy == _copies)
        {
            CopyLabel = Labels.Copy;
        }
    }

    // New agent names its tmux session "sindri-<act id>" on a server of the kind "sindri". A team called sindri has that kind too, with lanes such as "sindri-api":
    // an act id is 8 to 32 of a-z and 0-9 (the server's own rule), which leaves out most lanes, and the server refuses the rest (it recorded no such start).
    private static string ActOf(SessionRowView row) =>
        row is { Worktree.Length: > 0, Host.Session: { } name } && string.Equals(row.Host.SocketKind, "sindri", StringComparison.Ordinal)
        && name.StartsWith(ActPrefix, StringComparison.Ordinal) && name[ActPrefix.Length..] is { Length: >= 8 and <= 32 } act && act.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c))
            ? act
            : string.Empty;

    // The argv as one shell line; empty when there is none, or when an argument or the folder holds a control character (a line break in a pasted line would run its rest).
    private static string Command(IReadOnlyList<string>? argv, string? cwd) =>
        argv is { Count: > 0 } && !argv.Append(cwd ?? string.Empty).Any(static a => a.Any(char.IsControl)) ? string.Join(' ', argv.Select(Quote)) : string.Empty;

    // POSIX single quotes around every word that is empty or holds a character the shell could read (a space, $, ;, &, a quote: an embedded ' becomes '\'').
    private static string Quote(string word) =>
        word.Length > 0 && !word.AsSpan().ContainsAnyExcept(_plain) ? word : "'" + word.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
