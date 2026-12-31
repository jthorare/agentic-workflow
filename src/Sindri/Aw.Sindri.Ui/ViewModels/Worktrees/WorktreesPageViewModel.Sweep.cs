using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The sweep (<see cref="WorktreesPageViewModel"/>, continued): Sweep sends the dry run and lists what would go; Confirm sends the real one, Keep or Esc sends nothing.
/// While a call is on its way the button says so and another press does nothing.
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    private static readonly string[] _sweepProperties = [nameof(IsSweepAsking), nameof(IsSweepBusy), nameof(SweepText), nameof(SweepName)];

    /// <summary>Where the sweep stands.</summary>
    public SweepPhase Phase
    {
        get;
        private set
        {
            Set(ref field, value);
            foreach (var name in _sweepProperties)
            {
                OnChanged(name);
            }
        }
    }

    /// <summary>True while the page asks Confirm or Keep.</summary>
    public bool IsSweepAsking => Phase == SweepPhase.Asking;

    /// <summary>True while the dry run or the sweep is on its way.</summary>
    public bool IsSweepBusy => Phase is SweepPhase.Checking or SweepPhase.Sweeping;

    /// <summary>The Sweep button's words: "Sweep", "Checking…" or "Sweeping…".</summary>
    public string SweepText => Phase switch
    {
        SweepPhase.Checking => Labels.WorktreeSweepChecking,
        SweepPhase.Sweeping => Labels.WorktreeSweeping,
        SweepPhase.Idle or SweepPhase.Asking => Labels.WorktreeSweep,
        _ => Labels.WorktreeSweep,
    };

    /// <summary>The Sweep button's accessible name: the busy words while busy.</summary>
    public string SweepName => IsSweepBusy ? SweepText : Labels.WorktreeSweepName;

    /// <summary>The question after the dry run ("Remove 3 clean, merged worktrees?").</summary>
    public string SweepAskText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>What the dry run would remove, one line each: branch and path.</summary>
    public ObservableCollection<string> SweepCandidates { get; } = [];

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The Confirm button's words.</summary>
    public string SweepConfirmText => Labels.WorktreeSweepConfirm;

    /// <summary>The Confirm button's accessible name.</summary>
    public string SweepConfirmName => Labels.WorktreeSweepConfirmName;

    /// <summary>The Keep button's words.</summary>
    public string SweepKeepText => Labels.WorktreeKeep;

    /// <summary>The Keep button's accessible name.</summary>
    public string SweepKeepName => Labels.WorktreeSweepKeepName;
#pragma warning restore CA1822, MA0041

    /// <summary>Sweep was pressed: sends the dry run and asks with its answer. Nothing is removed. A press while a call is on its way, or while the page asks, does nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the question, or "nothing to sweep", is shown.</returns>
    internal async Task AskSweep(CancellationToken cancellationToken)
    {
        if (_url is not { } url || Phase != SweepPhase.Idle)
        {
            return;
        }

        (NoteText, ErrorText, ErrorCode) = (string.Empty, string.Empty, string.Empty);
        Phase = SweepPhase.Checking;
        var found = await _api.SweepWorktrees(url, apply: false, cancellationToken).ConfigureAwait(true);
        if (found.IsError)
        {
            Phase = SweepPhase.Idle;
            Fail(Labels.WorktreeSweepFailed, found.Error);
            return;
        }

        if (found.Value.Reclaimed.Count == 0)
        {
            Phase = SweepPhase.Idle;
            Say(Labels.WorktreeSweepNothing);
            return;
        }

        SweepCandidates.Clear();
        foreach (var worktree in found.Value.Reclaimed)
        {
            SweepCandidates.Add(worktree.Branch.Length > 0 ? worktree.Branch + " · " + worktree.Path : worktree.Path);
        }

        SweepAskText = Labels.WorktreeSweepAsk(SweepCandidates.Count);
        Phase = SweepPhase.Asking;
    }

    /// <summary>Keep, or Esc: backs out of the question. Nothing is sent, and focus goes back to the Sweep button.</summary>
    internal void KeepSweep()
    {
        if (Phase != SweepPhase.Asking)
        {
            return;
        }

        Phase = SweepPhase.Idle;
        Focus(row: null);
    }

    /// <summary>Confirm: sends the sweep, says what it removed and what it kept, and reads the list again. A second press while it runs sends nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the result is shown.</returns>
    internal async Task ConfirmSweep(CancellationToken cancellationToken)
    {
        if (_url is not { } url || Phase != SweepPhase.Asking)
        {
            return;
        }

        Phase = SweepPhase.Sweeping;
        try
        {
            var swept = await _api.SweepWorktrees(url, apply: true, cancellationToken).ConfigureAwait(true);
            if (swept.IsError)
            {
                Fail(Labels.WorktreeSweepFailed, swept.Error);
                return;
            }

            await Refresh(url, cancellationToken).ConfigureAwait(true);
            ShowSwept(swept.Value);
        }
        finally
        {
            Phase = SweepPhase.Idle;
            Focus(row: null);
        }
    }

    // The result: how many went and how many stayed; the ones that stayed because they turned dirty go in the banner (SND-WT-004).
    private void ShowSwept(SweepWorktreesResult swept)
    {
        var dirty = swept.Skipped.Where(static s => string.Equals(s.Code, Labels.WorktreeDirtyCode, StringComparison.Ordinal)).ToList();
        if (dirty.Count > 0)
        {
            (ErrorText, ErrorCode) = (Labels.WorktreeSweepKeptDirty(dirty.Select(static s => Labels.WorktreeSweepKept(s.WorktreeId, s.Code, s.Reason))), Labels.WorktreeDirtyCode);
        }

        var result = Labels.WorktreeSwept(swept.Reclaimed.Count, swept.Skipped.Count);
        if (ShowRetry)
        {
            Announce(result);   // the re-read failed: its failed text stands, and the result is still said
            return;
        }

        Say(result);
    }
}
