using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Opens the card behind an outcome at its proof, also a card that left the board as finished (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Opens the evidence of a comparison; <see cref="LinkLaunch.FailedText"/> is the line under it after a refusal.</summary>
    public LinkLaunch EvidenceLaunch { get; }

    /// <summary>What was changed on the board to show the card, or why it can't be shown; empty otherwise.</summary>
    public string OutcomeNotice
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasOutcomeNotice));
        }
    } = string.Empty;

    /// <summary>True when there is a notice.</summary>
    public bool HasOutcomeNotice => OutcomeNotice.Length > 0;

    /// <summary>Opens the card's details at its proof.</summary>
    /// <param name="card">The card's id.</param>
    /// <param name="cancellationToken">Cancels the read of a finished card.</param>
    /// <returns>A task that ends when the card's stored fields are shown; the panel itself opens at once.</returns>
    internal Task FocusOutcomeCard(string card, CancellationToken cancellationToken)
    {
        OutcomeNotice = string.Empty;
        if (Columns.FirstOrDefault(c => c.All.Any(one => IsCard(one, card))) is not { } column)
        {
            return OpenFinished(card, cancellationToken);
        }

        var shown = column.All.First(one => IsCard(one, card));
        if (!column.Cards.Contains(shown))
        {
            ClearFilter();
            SetRadar(on: false);
            OutcomeNotice = Labels.OutcomeFilterCleared;
        }

        column.IsCollapsed = false;
        SelectCard(shown);
        ShowDetailPropertiesTab();
        return Task.CompletedTask;
    }

    /// <summary>Opens the file behind a comparison of the open card.</summary>
    /// <param name="outcome">The comparison.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the system took the file.</returns>
    internal Task<bool> OpenEvidence(BoardProofOutcome outcome, CancellationToken cancellationToken) =>
        outcome.Evidence is { } evidence ? SafeEvidenceOpener.Open(EvidenceLaunch, evidence, cancellationToken) : Task.FromResult(false);

    private static bool IsCard(BoardCardViewModel card, string id) => string.Equals(card.Id, id, StringComparison.Ordinal);

    private void ClearDrafts()
    {
        ClearIssueDraft();
        ClearPrDraft();
        ClearBranchDraft();
        EvidenceLaunch.Reset();
    }

    /// <summary>Closes the right Card Detail Panel and stops any active side-rail chat stream.</summary>
    internal void CloseDetail()
    {
        OutcomeNotice = string.Empty;
        SelectCard(card: null);
    }

    // The outcome names the card well enough to open it at once; its notes and fields follow with the read.
    private async Task OpenFinished(string id, CancellationToken cancellationToken)
    {
        if (_url is not { } url || _outcomes?.GetValueOrDefault(id) is not { } known)
        {
            return;
        }

        if (SelectedCard is not { IsReadOnly: true } open || !IsCard(open, id))
        {
            var stub = new BoardCardRowView(id, known.Column, known.CardTitle, PrimaryPr: known.PrimaryPr);
            open = new BoardCardViewModel(new BoardCardView(stub), _ports) { IsReadOnly = true };
            open.SetRepo(Repo);
            SelectCard(open);
        }

        ShowDetailPropertiesTab();
        var read = await _api.GetStoredCard(url, id, cancellationToken).ConfigureAwait(true);
        if (!ReferenceEquals(SelectedCard, open))
        {
            return;
        }

        if (read.IsSuccess && read.Value.Card is { } row)
        {
            open.Update(new BoardCardView(row));
        }
        else if (read.IsError)
        {
            OutcomeNotice = Labels.OutcomeCardFailed(Labels.InstanceRefused(read.Error));
        }
    }

    // a finished card that is back on the board is the board's card again
    private void SwapReopened()
    {
        if (SelectedCard is { IsReadOnly: true } open && Columns.SelectMany(static c => c.All).FirstOrDefault(c => IsCard(c, open.Id)) is { } back)
        {
            SelectCard(back);
            ShowDetailPropertiesTab();
        }
    }
}
