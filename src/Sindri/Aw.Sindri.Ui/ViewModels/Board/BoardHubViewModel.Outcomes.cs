using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the board's cards proved: the top line's ratio and chips, the finished board's list and the Done cards' badges (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private const int OutcomeChipCount = 3;

    private Dictionary<string, BoardCardOutcomeView>? _outcomes;   // null until the drawn board's outcomes are read
    private bool _outcomesGated;
    private int _outcomesReads;   // counts the reads asked for; only the newest one's answer shows
    private int _provenCount;

    /// <summary>The first outcomes, as chips on the top line.</summary>
    public ObservableCollection<BoardOutcomeItem> OutcomeChips { get; } = [];

    /// <summary>Every verified outcome, the newest proof first.</summary>
    public ObservableCollection<BoardOutcomeItem> VerifiedOutcomes { get; } = [];

    /// <summary>Where the outcomes' read stands.</summary>
    internal OutcomesState Outcomes { get; private set; }

    /// <summary>True until the drawn board's outcomes are read for the first time.</summary>
    public bool IsReadingOutcomes => Outcomes == OutcomesState.Loading;

    /// <summary>True when the last read of the outcomes failed.</summary>
    public bool HasOutcomesError => Outcomes == OutcomesState.Error;

    /// <summary>True when the board asks for proof or a card has some: only then the ratio says something.</summary>
    public bool ShowsOutcomes => Outcomes == OutcomesState.Loaded && _outcomes is { Count: > 0 } && (_outcomesGated || _provenCount > 0);

    /// <summary>"5/7 proven".</summary>
    public string OutcomesRatioText => Labels.OutcomesRatio(_provenCount, _outcomes?.Count ?? 0);

    /// <summary>"5/7".</summary>
    public string OutcomesRatioShortText => Labels.OutcomesRatioShort(_provenCount, _outcomes?.Count ?? 0);

    /// <summary>The ratio's accessible name.</summary>
    public string OutcomesRatioName => Labels.OutcomesRatioName(_provenCount, _outcomes?.Count ?? 0);

    /// <summary>True when the chips don't show every outcome.</summary>
    public bool HasMoreOutcomes => ShowsOutcomes && VerifiedOutcomes.Count > OutcomeChipCount;

    /// <summary>"+4 more", or empty.</summary>
    public string MoreOutcomesText => HasMoreOutcomes ? Labels.OutcomesMore(VerifiedOutcomes.Count - OutcomeChipCount) : string.Empty;

    /// <summary>True when the board has cards and every one of them is done.</summary>
    public bool IsBoardFinished { get; private set => Set(ref field, value); }

    /// <summary>True when the finished board lists its outcomes.</summary>
    public bool ShowsVerifiedOutcomes => IsBoardFinished && ShowsOutcomes && VerifiedOutcomes.Count > 0;

    /// <summary>Reads the drawn board's outcomes. A failure leaves the board as it is and shows a Retry.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when they are shown.</returns>
    internal async Task LoadOutcomes(CancellationToken cancellationToken)
    {
        if (_url is not { } url || _drawn is not { } board)
        {
            return;
        }

        var asked = ++_outcomesReads;
        if (_outcomes is null)
        {
            SetOutcomes(OutcomesState.Loading);
        }

        var read = await _api.GetBoardOutcomes(url, board, cancellationToken).ConfigureAwait(true);
        if (asked != _outcomesReads)
        {
            return;   // another board, or a newer read of this one
        }

        if (read.IsError)
        {
            SetOutcomes(OutcomesState.Error);
            return;
        }

        List<BoardCardOutcomeView> served = [.. (read.Value.Outcomes ?? []).DistinctBy(static o => o.Card, StringComparer.Ordinal)];
        (_outcomesGated, _provenCount) = (read.Value.IsGated(), read.Value.ProvenCount);
        _outcomes = served.ToDictionary(static o => o.Card, StringComparer.Ordinal);

        // why the same instance: the lists keep the control of an item that didn't change, and the focus on it
        var old = VerifiedOutcomes.ToDictionary(static item => item);
        List<BoardOutcomeItem> items = [.. served.Select(BoardOutcomeItem.Of).OfType<BoardOutcomeItem>().Select(item => old.GetValueOrDefault(item, item))];
        Patch.To(VerifiedOutcomes, items);
        Patch.To(OutcomeChips, [.. items.Take(OutcomeChipCount)]);
        SetOutcomes(OutcomesState.Loaded);
        DrawProofBadges();
    }

    private void SetOutcomes(OutcomesState state)
    {
        Outcomes = state;
        Changed(
            nameof(Outcomes), nameof(IsReadingOutcomes), nameof(HasOutcomesError), nameof(ShowsOutcomes),
            nameof(OutcomesRatioText), nameof(OutcomesRatioShortText), nameof(OutcomesRatioName),
            nameof(HasMoreOutcomes), nameof(MoreOutcomesText), nameof(ShowsVerifiedOutcomes));
    }

    private void DrawProofBadges()
    {
        if (_outcomes is null)
        {
            return;
        }

        foreach (var card in Columns.SelectMany(static c => c.All))
        {
            card.ProofBadge = card is { CardKind: 0, IsDoneColumn: true } ? BadgeOf(card.Id) : null;
        }

        Finished.ShowProofs(BadgeOf);
    }

    private BoardProofBadge BadgeOf(string card) => BoardProofBadge.Of(_outcomes?.GetValueOrDefault(card), _outcomesGated);

    // the board was drawn: its cards may have moved, and new ones have no badge yet
    private void RefreshBoardFinished(int finished)
    {
        var stored = Columns.SelectMany(static c => c.All).Where(static c => c.CardKind == 0).ToList();
        IsBoardFinished = stored.Count + finished > 0 && stored.TrueForAll(static c => c.IsDoneColumn);
        OnChanged(nameof(ShowsVerifiedOutcomes));
        DrawProofBadges();
    }

    private void ClearOutcomes()
    {
        _outcomesReads++;
        (_outcomes, _outcomesGated, _provenCount) = (null, false, 0);
        OutcomeChips.Clear();
        VerifiedOutcomes.Clear();
        IsBoardFinished = false;
        SetOutcomes(OutcomesState.None);
    }
}
