using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Boards tab: one board, one column at a time. What was read stays on the screen while the link is gone. Nothing is kept on disk. A move is sent once per
/// tap, and the board is read again whatever came back.
/// </summary>
internal sealed class BoardsViewModel : ObservableObject, IPhoneTab
{
    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly ObservableCollection<PhoneBoardCard> _cards = [];
    private IReadOnlyList<BoardRowView> _all = [];
    private ComposedBoardView? _board;
    private string? _boardId;
    private string? _column;
    private int _generation;
    private bool _moving;
    private bool _radar;

    internal BoardsViewModel(ISindriApi api, Func<Uri> address)
    {
        (_api, _address) = (api, address);
        Reload = new PhoneCommand(Load);
    }

    /// <summary>Gets the boards to pick from, empty with one board.</summary>
    public IReadOnlyList<PhoneChoice> Boards { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the pill that lists the PRs left behind, or null when there are none.</summary>
    public PhoneChoice? LeftBehind { get; private set => Set(ref field, value); }

    /// <summary>Gets the columns of the board.</summary>
    public IReadOnlyList<PhoneChoice> Columns { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets what says the left-behind reasons can't be trusted now, or null.</summary>
    public string? SourceText { get; private set => Set(ref field, value); }

    /// <summary>Gets the row of pills: the columns, then the left-behind pill when there is one.</summary>
    public IReadOnlyList<PhoneChoice> Pills { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the cards of the shown column.</summary>
    public IReadOnlyList<PhoneBoardCard> Cards => _cards;

    /// <summary>Gets a value indicating whether nothing was read yet and a read is under way.</summary>
    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets the line for a screen with no card, or null.</summary>
    public string? Empty { get; private set => Set(ref field, value); }

    /// <summary>Gets what an empty column says under its line, or null.</summary>
    public string? EmptyHint { get; private set => Set(ref field, value); }

    /// <summary>Gets Sindri's own words for the last call that failed, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Reads the boards and the shown one.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        IsLoading = _board is null;
        var listed = await _api.ListBoards(_address(), CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        if (listed.IsError)
        {
            (IsLoading, Problem) = (false, listed.Error.Message);
            return;
        }

        _all = listed.Value.Boards ?? [];
        _boardId = _all.FirstOrDefault(b => string.Equals(b.Id, _boardId, StringComparison.Ordinal))?.Id ?? (_all.Count > 0 ? _all[0].Id : null);
        if (_boardId is null)
        {
            (_board, IsLoading, Problem) = (null, false, null);
            Show();
            return;
        }

        var read = await _api.GetBoard(_address(), _boardId, CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        IsLoading = false;
        if (read.IsError)
        {
            Problem = read.Error.Message;
            return;
        }

        _board = read.Value.Board;
        Problem = null;
        Show();
    }

    private void Show()
    {
        Boards = _all.Count < 2 ? [] : [.. _all.Select(b => new PhoneChoice(b.Name, string.Equals(b.Id, _board?.Board.Id, StringComparison.Ordinal), new PhoneCommand(() => Pick(b.Id))))];
        if (_board is null)
        {
            _cards.Clear();
            (Columns, Pills, LeftBehind, SourceText, Empty, EmptyHint) = ([], [], null, null, "No board yet. Make one in Sindri on the computer.", null);
            return;
        }

        var columns = _board.Board.Columns ?? [];
        _column = columns.Contains(_column, StringComparer.Ordinal) ? _column : columns.FirstOrDefault(static c => string.Equals(c, "In Progress", StringComparison.Ordinal)) ?? (columns.Count > 0 ? columns[0] : null);
        ShowPill(_board);
        Columns = [.. columns.Select(c => new PhoneChoice(
            string.Create(CultureInfo.InvariantCulture, $"{c} {In(c).Count}"), !_radar && string.Equals(c, _column, StringComparison.Ordinal), new PhoneCommand(() => Turn(c))))];
        Pills = LeftBehind is null ? Columns : [.. Columns, LeftBehind];
        ShowCards();
    }

    private void ShowCards()
    {
        _cards.Follow(_radar ? Left() : _column is null ? [] : In(_column), static c => c.Key);
        (Empty, EmptyHint) = Cards.Count > 0 ? (null, null) : _radar ? (Labels.BoardRadarEmpty, null) : ($"{_column} is empty", "Cards show here when they move to this column.");
    }

    // Idle time is counted against the clock, so while GitHub doesn't sync a merged PR starts to look left behind: no pill then, as on the desktop.
    // An open list stays when its last PR goes, so that no card of a column appears under the finger.
    private void ShowPill(ComposedBoardView board)
    {
        var stale = board.Github is { Usable: false };
        SourceText = board.Github is { Usable: false } github ? Labels.BoardGithubStale(github.LastCode) : null;
        _radar &= !stale;
        var count = board.LeftBehind;
        LeftBehind = !stale && (count > 0 || _radar) ? new PhoneChoice(Labels.BoardLeftBehind(count), _radar, new PhoneCommand(ToggleRadar)) : null;
    }

    private List<PhoneBoardCard> In(string column) =>
    [
        .. (_board?.Cards ?? []).Where(c => string.Equals(c.Card.Column, column, StringComparison.Ordinal)).Select(Card),
        .. (_board?.PrOnly ?? []).Where(c => string.Equals(c.Column, column, StringComparison.Ordinal)).Select(static c => new PhoneBoardCard(c.Pr.Title, PrChips(c.Pr), [])),
        .. (_board?.SessionOnly ?? []).Where(c => string.Equals(c.Column, column, StringComparison.Ordinal))
            .Select(static c => new PhoneBoardCard(c.Title, [.. Plain(Some(c.IssueKey)), .. Agent(c.State)], [])),
    ];

    // Every column's PRs with a radar reason. A card the owner took out of automation stays out, as in the served count.
    private List<PhoneBoardCard> Left() =>
    [
        .. (_board?.Cards ?? []).Where(static c => !c.Card.HandsOff && c.Pr?.Radar is not null).Select(c => In(c.Card.Column, Card(c))),
        .. (_board?.PrOnly ?? []).Where(static c => c.Pr.Radar is not null).Select(static c => In(c.Column, new PhoneBoardCard(c.Pr.Title, PrChips(c.Pr), []))),
    ];

    // The list mixes every column, so each card says which one it is in.
    private static PhoneBoardCard In(string column, PhoneBoardCard card) => card with { Chips = [new(column, PhoneTone.Neutral), .. card.Chips] };

    private void ToggleRadar()
    {
        _radar = !_radar;
        Show();
    }

    private PhoneBoardCard Card(BoardCardView card) => new(
        card.Card.Title,
        [
            .. Plain(Some(card.Card.IssueKey)),
            .. Agent(card.LatestRun?.Status),
            .. card.LatestRun?.WaitingQuestion is null && card.Decisions is not { Count: > 0 } ? [] : (PhoneChip[])[new("needs you", PhoneTone.Warning)],
            .. card.Pr is { } pr ? PrChips(pr) : Plain(Some(card.Card.PrimaryPr)),
        ],
        [.. (_board?.Board.Columns ?? []).Where(c => !string.Equals(c, card.Card.Column, StringComparison.Ordinal))
            .Select(c => new PhoneChoice(c, IsOn: false, new PhoneCommand(() => Move(card.Card, c))))])
    {
        Of = string.Create(CultureInfo.InvariantCulture, $"{card.Card.Id}@{card.Card.Version}"),
    };

    private static List<PhoneChip> PrChips(BoardPrStatusView pr) =>
    [
        .. BoardBucket.Of(pr.Radar) is { } bucket ? (PhoneChip[])[new(bucket.Label, BucketTone(bucket.Tone))] : [],
        .. Plain(Some(pr.Pr, pr.Draft ? "draft" : null)),
        .. string.IsNullOrEmpty(pr.Ci) || string.Equals(pr.Ci, "none", StringComparison.Ordinal) ? [] : (PhoneChip[])[new("checks " + pr.Ci, CiTone(pr.Ci))],
        .. Labels.BoardReview(pr.Review) is { Length: > 0 } review ? (PhoneChip[])[new(review, ReviewTone(pr.Review))] : [],
        .. pr.Conflict is true ? (PhoneChip[])[new("conflict", PhoneTone.Error)] : [],
    ];

    private static PhoneTone BucketTone(BoardTone tone) => tone switch
    {
        BoardTone.Ok => PhoneTone.Ok,
        BoardTone.Error => PhoneTone.Error,
        BoardTone.Waiting => PhoneTone.Warning,
        BoardTone.Running => PhoneTone.Primary,
        BoardTone.Neutral or _ => PhoneTone.Neutral,
    };

    private static PhoneTone CiTone(string ci) => ci switch
    {
        "pass" => PhoneTone.Ok,
        "fail" => PhoneTone.Error,
        "running" => PhoneTone.Primary,
        _ => PhoneTone.Neutral,
    };

    private static PhoneTone ReviewTone(string? review) => review switch
    {
        "approved" => PhoneTone.Ok,
        "waiting" or "changes_requested" => PhoneTone.Warning,
        _ => PhoneTone.Neutral,
    };

    // A run's or a session's state. A waiting one says "needs you" by itself.
    private static IEnumerable<PhoneChip> Agent(string? status) => status switch
    {
        null or "" or "waiting" => [],
        "running" => [new("agent running", PhoneTone.Ok)],
        "queued" => [new("agent queued", PhoneTone.Primary)],
        "failed" => [new("run failed", PhoneTone.Error)],
        _ => [new(status, PhoneTone.Neutral)],
    };

    private static List<PhoneChip> Plain(List<string> texts) => [.. texts.Select(static t => new PhoneChip(t, PhoneTone.Neutral))];

    private static List<string> Some(params string?[] values) => [.. values.OfType<string>().Where(static v => v.Length > 0)];

    private Task Pick(string board)
    {
        (_boardId, _radar) = (board, false);
        return Load();
    }

    private void Turn(string column)
    {
        (_column, _radar) = (column, false);
        Show();
    }

    private async Task Move(BoardCardRowView card, string column)
    {
        if (_moving)
        {
            return;
        }

        _moving = true;
        try
        {
            var moved = await _api.MoveBoardCard(_address(), card.Id, column, card.Version, CancellationToken.None).ConfigureAwait(true);
            await Load().ConfigureAwait(true);
            if (moved.IsError)
            {
                Problem = moved.Error.Message;
            }
        }
        finally
        {
            _moving = false;
        }
    }
}
