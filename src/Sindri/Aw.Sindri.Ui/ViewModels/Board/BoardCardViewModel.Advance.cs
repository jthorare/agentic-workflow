namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What is known about the card's pull request, and the question before a card whose pull request isn't known to be merged advances into a done column (<see cref="BoardCardViewModel"/>, continued; issue 6340).</summary>
internal sealed partial class BoardCardViewModel
{
    private static readonly string[] _advanceProps = [nameof(IsAskingAdvance), nameof(AdvanceQuestion), nameof(AdvanceConfirmText), nameof(AdvanceKeepName), nameof(CanAnswerAdvance)];

    // true when a workflow run of the card started an agent, also after the run ended
    private bool _ranAgent;
    private string? _askedColumn;

    /// <summary>True when a session is linked to the card, or one of its workflow runs started an agent.</summary>
    internal bool HadAgent => IsSessionOnly || SessionCount > 0 || LatestRunLaunchSession.Length > 0 || _ranAgent;

    /// <summary>True when the agent of an earlier run is all the card has: no session is linked to it now.</summary>
    internal bool IsAgentGone => _ranAgent && SessionCount == 0;

    /// <summary>True while the card asks whether to move.</summary>
    public bool IsAskingAdvance => _askedColumn is not null;

    /// <summary>False while a move of the card is under way, so an answer can't start a second one.</summary>
    public bool CanAnswerAdvance => !_moving && !_runningQuickAction;

    /// <summary>What is known about the pull request, and the question; empty when nothing is asked.</summary>
    public string AdvanceQuestion =>
        _askedColumn is not { } column ? string.Empty
        : IsPrClosed ? Labels.BoardAdvanceClosed(PrNumberText, column)
        : _pr is null ? Labels.BoardAdvanceNotKnown(PrNumberText, column)
        : _pr.Draft ? Labels.BoardAdvanceDraft(PrNumberText, column)
        : Labels.BoardAdvanceOpen(PrNumberText, column);

    /// <summary>The yes button.</summary>
    public string AdvanceConfirmText => Labels.BoardAdvanceConfirm(_askedColumn ?? string.Empty);

    /// <summary>The no button's accessible name.</summary>
    public string AdvanceKeepName => Labels.BoardAdvanceKeepName(Column);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The no button.</summary>
    public string AdvanceKeepText => Labels.Keep;
#pragma warning restore CA1822, MA0041

    /// <summary>Asks instead of moving when the column is a done one and the card's pull request isn't known to be merged.</summary>
    /// <param name="column">The column the card would advance to.</param>
    /// <returns>True when the card asks now, so the caller doesn't move it.</returns>
    internal bool AsksBeforeAdvance(string? column)
    {
        if (!NeedsAnswer(column))
        {
            return false;
        }

        NoteText = string.Empty;
        QuickActionStatusText = string.Empty;
        SetAsked(column);
        return true;
    }

    /// <summary>Answers yes: moves the card.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the move finishes.</returns>
    internal Task ConfirmAdvanceAsync(CancellationToken cancellationToken) =>
        CanAnswerAdvance && _askedColumn is { } column
            ? RunQuickActionAsync(BoardCardQuickActionResolver.MoveAction(AdvanceConfirmText, column), cancellationToken)
            : Task.CompletedTask;

    /// <summary>Answers no: the card stays where it is.</summary>
    internal void KeepColumn() => SetAsked(column: null);

    /// <summary>True when <paramref name="other"/> stands for this card on the board now: a pull request alone becomes a stored card, with a new id, when it moves.</summary>
    /// <param name="other">A card on the board.</param>
    /// <returns>True when it is the same card.</returns>
    internal bool IsShownAs(BoardCardViewModel other) =>
        string.Equals(other.Id, Id, StringComparison.Ordinal) || (IsPrOnly && string.Equals(other.PrimaryPr, PrimaryPr, StringComparison.OrdinalIgnoreCase));

    private bool NeedsAnswer(string? column) => column is not null && ShowsPr && !IsPrMerged && BoardColumnViewModel.IsDoneName(column);

    // the question goes when it no longer fits: the card left its column, or its pull request merged
    private void RefreshAdvance()
    {
        var stillFits = NeedsAnswer(_askedColumn)
            && QuickActionMenuItems.Any(a => a.Kind == BoardCardQuickActionKind.MoveToColumn && string.Equals(a.TargetColumn, _askedColumn, StringComparison.OrdinalIgnoreCase));
        SetAsked(stillFits ? _askedColumn : null);
    }

    private void SetMoving(bool moving)
    {
        _moving = moving;
        OnChanged(nameof(CanAnswerAdvance));
    }

    private void SetAsked(string? column)
    {
        _askedColumn = column;
        foreach (var name in _advanceProps)
        {
            OnChanged(name);
        }
    }
}
