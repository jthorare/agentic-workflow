#pragma warning disable MA0182 // see TerminalViewViewModel.cs
namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): Remove worktree on a session that ended and had a worktree of its own (issue 7073).</summary>
internal sealed partial class TerminalViewViewModel
{
    // The act ids whose worktree is gone or on its way out: the list still names the worktree of an ended session.
    private readonly HashSet<string> _treesRemoved = new(StringComparer.Ordinal);

    /// <summary>True when the session ended, whether its pane still stands (Ended) or not (Gone), and its worktree is still there.</summary>
    public bool CanRemoveWorktree => State is TerminalState.Ended or TerminalState.Gone && WorktreeAct is { Length: > 0 } act && !_treesRemoved.Contains(act);

    private string? WorktreeAct => Target is { } t ? Acts?.WorktreeOf?.Invoke(t.Key) : null;

    // why: the answer is about the session the button was on; a pane that moved on meanwhile says nothing of it
    private async Task RemoveWorktree(CancellationToken cancellationToken)
    {
        if (!CanRemoveWorktree || WorktreeAct is not { } act || Acts?.RemoveWorktree is not { } remove)
        {
            return;
        }

        var version = TargetVersion;
        _ = _treesRemoved.Add(act);
        ActNote = Labels.TerminalRemovingWorktree;
        ButtonsChanged();
        var why = await remove(act, cancellationToken).ConfigureAwait(true);
        if (why is not null)
        {
            _ = _treesRemoved.Remove(act);   // it is still there: the button comes back
        }

        if (version == TargetVersion)
        {
            ActNote = why ?? Labels.TerminalWorktreeRemoved;
            ButtonsChanged();
        }
    }

    // why: the focused button may be the one that left, and the footer names the focused one
    private void ButtonsChanged()
    {
        if (Side == TerminalSide.Card)
        {
            var last = CardButtons.Count - 1;
            (Side, FocusedButton) = last < 0 ? (TerminalSide.List, 0) : (TerminalSide.Card, Math.Min(FocusedButton, last));
        }

        Refresh();
    }
}
