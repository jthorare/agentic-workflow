using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.ViewModels.Components;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The session sheet's header block and sections (<see cref="SessionSheetViewModel"/>, continued; agents spec §2): how long in its status, the ref's copy chip, the asking callout, and the fields in captioned groups.</summary>
internal sealed partial class SessionSheetViewModel
{
    private static readonly string[] _whereLabels =
    [
        Labels.ItemRepo, Labels.SheetWorktree, Labels.SheetLane, Labels.SheetLaunch, Labels.SheetInstance, Labels.SheetStep, Labels.SheetAttempt, Labels.CellProcess,
    ];

    private static readonly string[] _timingLabels = [Labels.SheetStarted, Labels.SheetSince, Labels.SheetStateSource];

    /// <summary>The fields in groups: where it is working, then timing; a group with no field is left out. The host has its own list.</summary>
    public IReadOnlyList<SessionSectionViewModel> Sections { get; private set => Set(ref field, value); } = [];

    /// <summary>Asks the Agents page whether a ref is a recently ended session and what resumes it: null when it is not one, empty when it has no resume command, else the command.</summary>
    internal Func<string, string?>? EndedResumeOf { get; set; }

    /// <summary>What the sheet of an ended session says about resuming it; empty for any other sheet.</summary>
    public string EndedResumeText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The Host group's caption.</summary>
    public string HostHeading { get; } = Labels.SheetHost;

    /// <summary>True when the session is asking: the amber callout shows.</summary>
    public bool IsAsking { get; private set => Set(ref field, value); }

    /// <summary>What the callout says.</summary>
    public string CalloutText { get; } = Labels.SheetAskingCallout;

    /// <summary>"In this status for 4m"; empty before a session is drawn.</summary>
    public string InStatusText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Started 2025-10-09 08:55:00"; empty when the start is not known.</summary>
    public string StartedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The repository and worktree, if known.</summary>
    public string RepoWorktreeSubtitle { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The full working directory, including any worktree.</summary>
    public string WorkingDirectory { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The directory's accessible label.</summary>
    public string DirectoryName => Labels.SheetWorkingDirectory + ": " + WorkingDirectory;

    /// <summary>The outcome of asking the desktop to open this folder.</summary>
    public string DirectoryProblem { get; private set => Set(ref field, value); } = string.Empty;

    private int _directoryAction;

    private void ResetDirectoryAction()
    {
        _directoryAction++;
        DirectoryProblem = string.Empty;
    }

    internal async Task OpenDirectory()
    {
        var action = ++_directoryAction;
        var opened = folders is not null && await folders.OpenFolder(WorkingDirectory).ConfigureAwait(true);
        if (action == _directoryAction)
        {
            DirectoryProblem = opened ? string.Empty : "Couldn’t open this folder. Check that it still exists on this computer.";
        }
    }

    /// <summary>Copies the working directory when it is known.</summary>
    public CopyAction? DirectoryCopy { get; private set => Set(ref field, value); }

    internal Task CopyDirectory(CancellationToken cancellationToken) => DirectoryCopy?.Run(WorkingDirectory, cancellationToken) ?? Task.CompletedTask;

    private void DrawDirectory(SessionView view)
    {
        // SessionRowView supplies a worktree path but no Git branch. A folder name need not match the checked-out branch.
        var repo = view.Session.Repo;
        var worktree = view.Session.Worktree;
        RepoWorktreeSubtitle = string.Join(" · ", new[]
        {
            string.Equals(Heading, view.Session.ProviderLabel, StringComparison.Ordinal) ? null : view.Session.ProviderLabel,
            string.IsNullOrWhiteSpace(repo) ? null : Labels.ItemRepo + " " + repo,
            string.IsNullOrWhiteSpace(worktree) ? null : Labels.SheetWorktree + " " + SessionPresentation.Folder(worktree),
            string.IsNullOrWhiteSpace(worktree) && string.IsNullOrWhiteSpace(repo) ? null : "Branch unavailable",
        }.Where(p => p is not null));
        if (!string.Equals(WorkingDirectory, view.Cwd, StringComparison.Ordinal))
        {
            ResetDirectoryAction();
            DirectoryCopy = null;
        }

        WorkingDirectory = view.Cwd ?? string.Empty;
        OnChanged(nameof(DirectoryName));
        const string label = "Copy working directory";
        DirectoryCopy ??= _catalog is { } catalog && !string.IsNullOrWhiteSpace(WorkingDirectory)
            ? new CopyAction(catalog.Clipboard, _clock, label, label) : null;
    }

    /// <summary>The copy chip of the session's ref; null before a session is drawn.</summary>
    public CopyAction? RefCopy { get; private set => Set(ref field, value); }

    /// <summary>Copies the session's ref.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes once the clipboard answered.</returns>
    internal Task CopyRef(CancellationToken cancellationToken) => RefCopy?.Run(Ref, cancellationToken) ?? Task.CompletedTask;

    /// <summary>The copy chip of the attach command, "tmux -S &lt;socket&gt; attach -t '=&lt;session&gt;'" (the '=' makes tmux match the name exactly, #3870); null when the session is not in tmux (#3710).</summary>
    public CopyAction? AttachCopy { get; private set => Set(ref field, value); }

    /// <summary>Copies the attach command.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes once the clipboard answered.</returns>
    internal Task CopyAttach(CancellationToken cancellationToken) => AttachCopy?.Run(_attachCommand, cancellationToken) ?? Task.CompletedTask;

    private string _attachCommand = string.Empty;

    // A session that ended: the page knows its resume command (or that it has none) from the row that opened the sheet.
    private void DrawEndedResume() =>
        EndedResumeText = EndedResumeOf?.Invoke(Ref) switch
        {
            null => string.Empty,
            "" => Labels.SheetNoResume,
            var command => Labels.SheetResumeWith(command),
        };

    private void DrawSections(SessionRowView session)
    {
        Sections = Group((Labels.SheetWhereWorking, _whereLabels), (Labels.SheetTiming, _timingLabels));
        IsAsking = string.Equals(session.State, "asking", StringComparison.Ordinal);
        InStatusText = session.Since == DateTimeOffset.MinValue
            ? string.Empty
            : Labels.SheetInStatusFor(Labels.Duration((long)Math.Max(0, (_clock.GetUtcNow() - session.Since).TotalSeconds)));
        StartedText = session.StartedAt is { } started ? Labels.SheetStarted + " " + Labels.SheetTime(started) : string.Empty;
        DrawAttach(session.Host);
        RefCopy = _catalog is { } catalog ? new CopyAction(catalog.Clipboard, _clock, Labels.SheetCopyRef + " " + session.Ref, Labels.SheetCopyRef) : null;
    }

    private List<SessionSectionViewModel> Group(params (string Heading, string[] Names)[] groups) =>
        [.. groups
            .Select(g => new SessionSectionViewModel(g.Heading, [.. Fields.Where(f => g.Names.Contains(f.Label, StringComparer.Ordinal))]))
            .Where(s => s.Fields.Count > 0)];

    // Only a session in tmux has a socket and a session name; the command is what a person types in a terminal to look at it.
    private void DrawAttach(SessionHostView host)
    {
        if (_catalog is { } catalog && host.Socket is { Length: > 0 } socket && host.Session is { Length: > 0 } session)
        {
            _attachCommand = $"tmux -S {Quoted(socket)} attach -t {Quoted("=" + session)}";
            AttachCopy = new CopyAction(catalog.Clipboard, _clock, Labels.SheetCopyAttach + " " + Ref, Labels.SheetCopyAttach);
        }
        else
        {
            _attachCommand = string.Empty;
            AttachCopy = null;
        }
    }

    // A value of only [A-Za-z0-9_./-] goes as it is; anything else is single-quoted, so no shell reads $, ;, ", ` or = in it (#3870).
    private static string Quoted(string value) =>
        value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '/' or '-') ? value : "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
