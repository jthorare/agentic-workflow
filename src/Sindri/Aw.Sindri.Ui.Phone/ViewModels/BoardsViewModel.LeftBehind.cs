using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The PRs left behind: the pill after the columns, and its list of those PRs from every column.</content>
internal sealed partial class BoardsViewModel
{
    private bool _radar;

    /// <summary>Gets the pill that lists the PRs left behind, or null when there are none.</summary>
    public PhoneChoice? LeftBehind { get; private set => Set(ref field, value); }

    /// <summary>Gets what says the left-behind reasons can't be trusted now, or null.</summary>
    public string? SourceText { get; private set => Set(ref field, value); }

    // What the page says when its card goes from the list that shows now.
    private string GoneNow => _radar ? CardLabels.NotLeftBehind : CardLabels.Gone;

    // Idle time is counted against the clock, so while GitHub doesn't sync a merged PR starts to look left behind: no pill then, as on the desktop.
    // An open list stays when its last PR goes, so that no card of a column appears under the finger.
    private void ShowPill(ComposedBoardView board)
    {
        SourceText = board.Github is { } github && !IsCap(github.LastCode) && (!github.Usable || github.LastCode is not null) ? Labels.BoardGithubStale(github.LastCode) : null;
        if (_radar && SourceText is not null)
        {
            // why: the card in front of a person stays there when the list closes by itself
            (_radar, _column) = (false, ColumnOf(board, Shown?.Id) ?? _column);
        }

        var count = board.LeftBehind;
        LeftBehind = SourceText is null && (count > 0 || _radar) ? new PhoneChoice(CardLabels.LeftBehindPill(count), _radar, new PhoneCommand(ToggleRadar)) : null;
    }

    // why: a source that synced once stays usable after a later sync fails (#5972); the time cap is not a failure, as on the desktop
    private static bool IsCap(string? code) => string.Equals(code, Labels.ContextCapCode, StringComparison.Ordinal);

    // why: the pill, its list and a card's chip go by the one line above, so a reason that can't be trusted now is said nowhere.
    // The list needs no rule of its own: it closes when that line comes.
    private BoardCardView Trusted(BoardCardView card) => SourceText is null || card.Pr is not { } pr ? card : card with { Pr = pr with { Radar = null } };

    private BoardPrOnlyCardView Trusted(BoardPrOnlyCardView card) => SourceText is null ? card : card with { Pr = card.Pr with { Radar = null } };

    private static string? ColumnOf(ComposedBoardView board, string? id) =>
        board.Cards?.FirstOrDefault(c => string.Equals(c.Card.Id, id, StringComparison.Ordinal))?.Card.Column
        ?? board.PrOnly?.FirstOrDefault(c => string.Equals("pr:" + c.Pr.Pr, id, StringComparison.Ordinal))?.Column;

    // Every column's PRs with a radar reason. A card the owner took out of automation stays out, as in the served count.
    private List<CardFacts> Left() =>
    [
        .. (_board?.Cards ?? []).Where(static c => !c.Card.HandsOff && c.Pr?.Radar is not null).Select(c => At(c.Card.Column, Stored(c))),
        .. (_board?.PrOnly ?? []).Where(static c => c.Pr.Radar is not null).Select(static c => At(c.Column, PullRequestOnly(c))),
    ];

    // The list mixes every column, so each card says which one it is in.
    private static CardFacts At(string column, CardFacts card) => card with { Chips = [new(column, PhoneTone.Neutral), .. card.Chips] };

    private void ToggleRadar()
    {
        _radar = !_radar;
        Panes.Forget();
        Show();
    }

    private static PhoneTone BucketTone(BoardTone tone) => tone switch
    {
        BoardTone.Ok => PhoneTone.Ok,
        BoardTone.Error => PhoneTone.Error,
        BoardTone.Waiting => PhoneTone.Warning,
        BoardTone.Running => PhoneTone.Primary,
        BoardTone.Neutral or _ => PhoneTone.Neutral,
    };
}
