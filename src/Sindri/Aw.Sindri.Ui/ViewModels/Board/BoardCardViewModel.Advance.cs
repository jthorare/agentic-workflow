namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What is known about the card's pull request, and the question before a card whose pull request isn't known to be merged advances into a done column (<see cref="BoardCardViewModel"/>, continued; issue 6340).</summary>
internal sealed partial class BoardCardViewModel
{
    private const string MergedWord = "Merged";

    private static readonly string[] _advanceProps = [nameof(IsAskingAdvance), nameof(AdvanceQuestion), nameof(AdvanceConfirmText), nameof(AdvanceKeepName)];

    // the server's word for the card; null until the server fills it
    private string? _statusWord;
    private string? _askedColumn;

    /// <summary>True when the card is bound to a pull request, open or not.</summary>
    internal bool HasLinkedPr => HasPr || PrimaryPr.Length > 0;

    /// <summary>True only when the server says that the card's pull request merged. A pull request that left the open list may also be closed, or not read.</summary>
    internal bool IsPrMerged => HasLinkedPr && string.Equals(_statusWord, MergedWord, StringComparison.Ordinal);

    /// <summary>True when a session is or was linked to the card, or its run has one.</summary>
    internal bool HadAgent => IsSessionOnly || SessionCount > 0 || LatestRunLaunchSession.Length > 0;

    /// <summary>True while the card asks whether to move.</summary>
    public bool IsAskingAdvance => _askedColumn is not null;

    /// <summary>What is known about the pull request, and the question; empty when nothing is asked.</summary>
    public string AdvanceQuestion =>
        _askedColumn is not { } column ? string.Empty
        : _pr is null ? Labels.BoardAdvanceNotKnown(LinkedPrNumber, column)
        : _pr.Draft ? Labels.BoardAdvanceDraft(LinkedPrNumber, column)
        : Labels.BoardAdvanceOpen(LinkedPrNumber, column);

    /// <summary>The yes button.</summary>
    public string AdvanceConfirmText => Labels.BoardAdvanceConfirm(_askedColumn ?? string.Empty);

    /// <summary>The no button's accessible name.</summary>
    public string AdvanceKeepName => Labels.BoardAdvanceKeepName(Column);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The no button.</summary>
    public string AdvanceKeepText => Labels.Keep;
#pragma warning restore CA1822, MA0041

    private string LinkedPrNumber => ExtractPrNumber(PrimaryPr.Length > 0 ? PrimaryPr : BoardText.Clean(_pr?.Pr));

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
        _askedColumn is { } column
            ? RunQuickActionAsync(BoardCardQuickActionResolver.MoveAction(AdvanceConfirmText, column), cancellationToken)
            : Task.CompletedTask;

    /// <summary>Answers no: the card stays where it is.</summary>
    internal void KeepColumn() => SetAsked(column: null);

    private bool NeedsAnswer(string? column) => column is not null && HasLinkedPr && !IsPrMerged && BoardColumnViewModel.IsDoneName(column);

    // the question goes when it no longer fits: the card left its column, or its pull request merged
    private void RefreshAdvance()
    {
        var stillFits = NeedsAnswer(_askedColumn)
            && QuickActionMenuItems.Any(a => a.Kind == BoardCardQuickActionKind.MoveToColumn && string.Equals(a.TargetColumn, _askedColumn, StringComparison.OrdinalIgnoreCase));
        SetAsked(stillFits ? _askedColumn : null);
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
