using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>
/// The sweep (<see cref="WorktreesPageViewModel"/>, continued): Sweep sends the dry run and lists what would go; Confirm sends the real one, Keep or Esc sends nothing.
/// While a call is on its way the button says so and another press does nothing.
/// </summary>
internal sealed partial class WorktreesPageViewModel
{
    private static readonly string[] _sweepProperties = [nameof(IsSweepAsking), nameof(IsSweepBusy), nameof(SweepText), nameof(SweepName)];

    private IReadOnlyList<string> _offered = [];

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
        try
        {
            var found = await _api.SweepWorktrees(url, apply: false, ids: null, cancellationToken).ConfigureAwait(true);
            if (found.IsError)
            {
                Fail(Labels.WorktreeSweepFailed, found.Error);
                return;
            }

            Offer(found.Value.Reclaimed);
        }
        finally
        {
            if (Phase == SweepPhase.Checking)
            {
                Phase = SweepPhase.Idle;
            }
        }
    }

    // The dry run's answer: the question over what it listed, or that there is nothing.
    private void Offer(IReadOnlyList<WorktreeView> found)
    {
        if (found.Count == 0)
        {
            Say(Labels.WorktreeSweepNothing);
            return;
        }

        SweepCandidates.Clear();
        foreach (var worktree in found)
        {
            SweepCandidates.Add(worktree.Branch.Length > 0 ? worktree.Branch + " · " + worktree.Path : worktree.Path);
        }

        _offered = [.. found.Select(static w => w.WorktreeId).OfType<string>()];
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

        (NoteText, ErrorText, ErrorCode) = (string.Empty, string.Empty, string.Empty);
        Phase = SweepPhase.Sweeping;
        try
        {
            var swept = await _api.SweepWorktrees(url, apply: true, _offered, cancellationToken).ConfigureAwait(true);
            await Refresh(url, cancellationToken).ConfigureAwait(true);   // a failed or timed-out sweep may have removed some
            if (swept.IsError)
            {
                Fail(Labels.WorktreeSweepFailed, swept.Error);
                return;
            }

            ShowSwept(swept.Value);
        }
        finally
        {
            Phase = SweepPhase.Idle;
            Focus(row: null);
        }
    }

    // The result: how many went and how many stayed; each one that stayed is named in the banner with its code.
    private void ShowSwept(SweepWorktreesResult swept)
    {
        if (swept.Skipped.Count > 0)
        {
            var kept = swept.Skipped.Select(static s => Labels.WorktreeSweepKept(s.WorktreeId, s.Code, s.Reason));
            var dirty = swept.Skipped.Count(static s => string.Equals(s.Code, Labels.WorktreeDirtyCode, StringComparison.Ordinal));
            ErrorText = dirty == swept.Skipped.Count ? Labels.WorktreeSweepKeptDirty(kept) : Labels.WorktreeSweepKeptSome(kept);
            ErrorCode = dirty > 0 ? Labels.WorktreeDirtyCode : swept.Skipped[0].Code;
        }

        Report(Labels.WorktreeSwept(swept.Reclaimed.Count, swept.Skipped.Count));
    }
}
