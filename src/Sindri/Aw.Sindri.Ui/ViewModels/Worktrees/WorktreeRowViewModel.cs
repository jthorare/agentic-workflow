using Aw.Sindri.Ui.Api.Worktrees;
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

    internal WorktreeRowViewModel(WorktreeView view, Func<WorktreeRowViewModel, CancellationToken, Task> remove, Action<string> open)
    {
        (View, _remove, _open) = (view, remove, open);
    }

    /// <summary>The worktree as served.</summary>
    internal WorktreeView View { get; }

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

    /// <summary>True when the row can be removed: the manager tracks it, so it has an id, and no remove of it is on its way.</summary>
    public bool CanRemove => View is { Tracked: true, WorktreeId.Length: > 0 } && !IsRemoving && !IsSending;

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

    /// <summary>True from Confirm until the server has answered.</summary>
    public bool IsSending
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanConfirm));
            OnChanged(nameof(CanRemove));
            OnChanged(nameof(ConfirmButtonText));
            OnChanged(nameof(ConfirmName));
        }
    }

    /// <summary>True while the row's question can be answered: not once it was.</summary>
    public bool CanConfirm => !IsSending;

    /// <summary>The summary assistive tech reads for the row: name, repo, kind, each state that holds, the PR, the size and the path.</summary>
    public string AccessibleName => string.Join(", ", ((string[])
    [
        TitleText, RepoText, KindText, IsDirty ? DirtyText : string.Empty, IsMissing ? Labels.WorktreeMissing : string.Empty,
        IsReclaimable ? Labels.WorktreeReclaimable : string.Empty, PrText, SizeText, PathText,
    ]).Where(static part => part.Length > 0));

    /// <summary>The state badge's words: "Being removed", or "Not read in time" for a worktree the server could not read, which counts as having changes.</summary>
    public string DirtyText => IsRemoving ? Labels.WorktreeRemoving : View.NotRead ? Labels.WorktreeNotRead : Labels.WorktreeDirty;

    /// <summary>What "Not read in time" means: the badge's tip and the row's help text; null for a worktree that was read.</summary>
    public string? DirtyTip => View.NotRead && !IsRemoving ? Labels.WorktreeNotReadTip : null;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The missing badge's words.</summary>
    public string MissingText => Labels.WorktreeMissing;

    /// <summary>The reclaimable badge's words.</summary>
    public string ReclaimableText => Labels.WorktreeReclaimable;

    /// <summary>The Remove action's words.</summary>
    public string RemoveText => Labels.WorktreeRemove;

    /// <summary>The Keep button's words.</summary>
    public string KeepText => Labels.WorktreeKeep;

    /// <summary>Open in Rex's words.</summary>
    public string OpenInRexText => Labels.WorktreeOpenInRex;
#pragma warning restore CA1822, MA0041

    /// <summary>The confirm button's words; "Removing…" once it was pressed.</summary>
    public string ConfirmButtonText => IsSending ? Labels.WorktreeRemovingNow : Labels.WorktreeRemoveConfirm;

    /// <summary>Open in Rex's accessible name; says why it is off when no session is bound.</summary>
    public string OpenInRexName => Labels.WorktreeActionName(Labels.WorktreeOpenInRex, TitleText) + (CanOpenInRex ? string.Empty : ". " + Labels.WorktreeNoSession);

    /// <summary>Open in Rex's tip: why it is off, or nothing.</summary>
    public string? OpenInRexTip => CanOpenInRex ? null : Labels.WorktreeNoSession;

    /// <summary>The Remove action's accessible name.</summary>
    public string RemoveName => Labels.WorktreeActionName(Labels.WorktreeRemove, TitleText);

    /// <summary>The confirm button's accessible name.</summary>
    public string ConfirmName => Labels.WorktreeActionName(ConfirmButtonText, TitleText);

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

    /// <summary>Asks first, naming the worktree; nothing is sent. A row with no id asks nothing.</summary>
    internal void AskRemove() => IsConfirming = CanRemove;

    /// <summary>Backs out of the question; a remove already sent can't be taken back.</summary>
    internal void Keep()
    {
        if (!IsSending)
        {
            IsConfirming = false;
        }
    }

    /// <summary>A remove of this worktree is on its way.</summary>
    internal void Sending() => IsSending = true;

    /// <summary>The server answered: the question and the busy words go.</summary>
    internal void Answered() => (IsConfirming, IsSending) = (false, false);

    /// <summary>Sends the remove after the question was asked. A second call while one is in flight does nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is shown.</returns>
    internal async Task ConfirmRemove(CancellationToken cancellationToken)
    {
        if (!IsConfirming || IsSending)
        {
            return;
        }

        Sending();
        try
        {
            await _remove(this, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            Answered();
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
