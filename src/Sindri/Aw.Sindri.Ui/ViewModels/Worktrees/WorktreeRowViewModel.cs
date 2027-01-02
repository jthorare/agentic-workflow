using Aw.Sindri.Contracts.Worktrees;
using Aw.Sindri.Ui.ViewModels.Resources;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// One worktree on the Worktrees page: its branch, repo, path and state in words, a Remove that asks first (tracked ones only: an untracked worktree has no id to remove by),
/// and Open in Rex, which is off while no session is bound to it.
/// </summary>
internal sealed class WorktreeRowViewModel : ObservableObject
{
    private const string ClaudeFolder = "/.claude/worktrees/";

    private readonly Func<WorktreeRowViewModel, CancellationToken, Task> _remove;
    private readonly Action<string> _open;
    private readonly Func<WorktreeRowViewModel, CancellationToken, Task> _ask;
    private readonly TimeZoneInfo _zone;

    internal WorktreeRowViewModel(WorktreeView view, Func<WorktreeRowViewModel, CancellationToken, Task> remove, Action<string> open,
        Func<WorktreeRowViewModel, CancellationToken, Task> ask, TimeZoneInfo zone)
    {
        (View, _remove, _open, _ask, _zone) = (view, remove, open, ask, zone);
    }

    /// <summary>The worktree as last served.</summary>
    internal WorktreeView View { get; private set; }

    /// <summary>Whether a served worktree is this row's: the same record at the same path.</summary>
    /// <param name="view">The worktree as served.</param>
    /// <returns>True when the row stays for it.</returns>
    internal bool IsFor(WorktreeView view) =>
        string.Equals(View.WorktreeId, view.WorktreeId, StringComparison.Ordinal) && string.Equals(View.Path, view.Path, StringComparison.Ordinal);

    /// <summary>Takes what a later read says. The row stays the same object, so its controls, the focus and a press on one of its buttons stay too.</summary>
    /// <param name="view">The worktree as served now.</param>
    internal void Update(WorktreeView view)
    {
        if (View == view)
        {
            return;
        }

        View = view;
        if (IsConfirming && !CanRemove)
        {
            IsConfirming = false;   // a tree that is being removed by now is not asked about
        }

        OnChanged(string.Empty);   // every word of the row comes from the view
    }

    /// <summary>The row's name: the branch, or the folder's name when the branch is unknown.</summary>
    public string TitleText => View.Branch.Length > 0 ? View.Branch : LastFolder(View.Path);

    /// <summary>The repo.</summary>
    public string RepoText => View.Repo;

    /// <summary>The absolute path.</summary>
    public string PathText => View.Path;

    /// <summary>"Tracked · git", "Tracked · clove", "Untracked · .claude/worktrees" or "Untracked · git".</summary>
    public string KindText => Labels.WorktreeKind(View.Tracked, Source);

    /// <summary>True while a remove of it runs. Git deletes '.git' first, so what the server reads then says nothing about changes.</summary>
    internal bool IsRemoving => View.RemovingSince is not null;

    /// <summary>True when the state badge shows: it has uncommitted or untracked files, or it is being removed.</summary>
    public bool IsDirty => View.Dirty || IsRemoving;

    /// <summary>True when only the record is left.</summary>
    public bool IsMissing => View.Missing && !IsRemoving;

    /// <summary>True when a sweep would remove it.</summary>
    public bool IsReclaimable => View.Reclaimable && !IsRemoving;

    /// <summary>True when a pull request state was served.</summary>
    public bool HasPr => View.PrState is { Length: > 0 };

    /// <summary>"PR open"; empty without one.</summary>
    public string PrText => View.PrState is { Length: > 0 } state ? Labels.WorktreePr(state) : string.Empty;

    /// <summary>True when its size was served.</summary>
    public bool HasSize => View.DiskBytes is not null;

    /// <summary>The size ("1.2 GB"); empty when not served.</summary>
    public string SizeText => View.DiskBytes is { } bytes ? ByteSize.Format(bytes) : string.Empty;

    /// <summary>True when the row can be removed: the manager tracks it, so it has an id.</summary>
    public bool CanRemove => View is { Tracked: true, WorktreeId.Length: > 0 } && !IsRemoving;

    /// <summary>True when a session is bound to it, so Open in Rex is on.</summary>
    public bool CanOpenInRex => View.Session is { Length: > 0 };

    /// <summary>True while the row asks "Remove?" and waits for the answer.</summary>
    public bool IsConfirming
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowActions));
        }
    }

    /// <summary>True when the row's actions show (not while it asks).</summary>
    public bool ShowActions => !IsConfirming;

    /// <summary>Which row of the list this is ("12 of 410"), for a screen reader; empty until the page has placed it.</summary>
    internal string Place
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                field = value;
                OnChanged(nameof(AccessibleName));
            }
        }
    } = string.Empty;

    /// <summary>The summary assistive tech reads for the row: name, repo, kind, each state that holds, the PR, the size, the path and its place in the list.</summary>
    public string AccessibleName => string.Join(", ", ((string[])
    [
        TitleText, RepoText, KindText, IsDirty ? DirtyText : string.Empty, IsMissing ? Labels.WorktreeMissing : string.Empty,
        IsReclaimable ? Labels.WorktreeReclaimable : string.Empty, PrText, SizeText, ReadText, PathText, Place,
    ]).Where(static part => part.Length > 0));

    /// <summary>The state badge's words: "Being removed", or "Not read in time" for a worktree the server could not read, which counts as having changes.</summary>
    public string DirtyText => IsRemoving ? Labels.WorktreeRemoving : View.Pending ? Labels.WorktreeReading : View.NotRead ? Labels.WorktreeNotRead : Labels.WorktreeDirty;

    /// <summary>What "Not read in time" means: the badge's tip and the row's help text; null for a worktree that was read.</summary>
    public string? DirtyTip => View.NotRead && !View.Pending && !IsRemoving ? Labels.WorktreeNotReadTip : null;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The missing badge's words.</summary>
    public string MissingText => Labels.WorktreeMissing;

    /// <summary>The reclaimable badge's words.</summary>
    public string ReclaimableText => Labels.WorktreeReclaimable;

    /// <summary>The Remove action's words.</summary>
    public string RemoveText => Labels.WorktreeRemove;

    /// <summary>The confirm button's words.</summary>
    public string ConfirmButtonText => Labels.WorktreeRemoveConfirm;

    /// <summary>The Keep button's words.</summary>
    public string KeepText => Labels.WorktreeKeep;

    /// <summary>Open in Rex's words.</summary>
    public string OpenInRexText => Labels.WorktreeOpenInRex;
#pragma warning restore CA1822, MA0041

    /// <summary>Open in Rex's accessible name; says why it is off when no session is bound.</summary>
    public string OpenInRexName => Labels.WorktreeActionName(Labels.WorktreeOpenInRex, TitleText) + (CanOpenInRex ? string.Empty : ". " + Labels.WorktreeNoSession);

    /// <summary>Open in Rex's tip: why it is off, or nothing.</summary>
    public string? OpenInRexTip => CanOpenInRex ? null : Labels.WorktreeNoSession;

    /// <summary>The Remove action's accessible name.</summary>
    public string RemoveName => Labels.WorktreeActionName(Labels.WorktreeRemove, TitleText);

    /// <summary>The confirm button's accessible name.</summary>
    public string ConfirmName => Labels.WorktreeActionName(Labels.WorktreeRemoveConfirm, TitleText);

    /// <summary>The Keep button's accessible name.</summary>
    public string KeepName => Labels.WorktreeActionName(Labels.WorktreeKeep, TitleText);

    /// <summary>The confirm's question; names the worktree.</summary>
    public string ConfirmText => Labels.WorktreeRemoveAsk(TitleText);

    private string Source => View switch
    {
        { Tracked: true, Strategy: "git_worktree" } => "git",
        { Tracked: true, Strategy.Length: > 0 } => View.Strategy,
        { Tracked: false } when View.Path.Replace('\\', '/').Contains(ClaudeFolder, StringComparison.Ordinal) => ".claude/worktrees",
        _ => "git",
    };

    /// <summary>When the row's state was read, for one that comes from the server's memory; empty otherwise.</summary>
    public string ReadText => View.ReadAt is { } at ? Labels.WorktreeReadAt(TimeZoneInfo.ConvertTime(at, _zone)) : string.Empty;

    /// <summary>True when the row says when it was read.</summary>
    public bool HasReadText => ReadText.Length > 0;

    /// <summary>Remove was pressed: reads the tree fresh, then asks.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the question shows, or the read failed.</returns>
    internal Task Ask(CancellationToken cancellationToken) => CanRemove ? _ask(this, cancellationToken) : Task.CompletedTask;

    /// <summary>Asks first, naming the worktree; nothing is sent. A row with no id asks nothing.</summary>
    internal void AskRemove() => IsConfirming = CanRemove;

    /// <summary>Backs out of the question.</summary>
    internal void Keep() => IsConfirming = false;

    /// <summary>Sends the remove after the question was asked. The page sends one remove per worktree at a time, so a second call while one is in flight sends nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is shown.</returns>
    internal async Task ConfirmRemove(CancellationToken cancellationToken)
    {
        if (!IsConfirming)
        {
            return;
        }

        try
        {
            await _remove(this, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            IsConfirming = false;
        }
    }

    /// <summary>Opens the bound session; does nothing when none is bound.</summary>
    internal void OpenInRex()
    {
        if (View.Session is { Length: > 0 } session)
        {
            _open(session);
        }
    }

    private static string LastFolder(string path)
    {
        var trimmed = path.Replace('\\', '/').TrimEnd('/');
        return trimmed[(trimmed.LastIndexOf('/') + 1)..];
    }
}
