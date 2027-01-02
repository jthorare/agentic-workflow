using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Boards tab: one board, one column at a time. What was read stays on the screen while the link is gone. The board that showed last is kept for the next
/// start, to look at only, see <see cref="SnapshotCache"/>. A move is sent once per tap, and the board is read again whatever came
/// back. A card opens as its own page, beside the list on the open phone.
/// </summary>
internal sealed partial class BoardsViewModel : ObservableObject, IPhoneTab
{
    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly ComputerSnapshots _snapshots;
    private readonly ObservableCollection<PhoneBoardCard> _cards = [];
    private IReadOnlyList<BoardRowView> _all = [];
    private ComposedBoardView? _board;
    private string? _boardId;
    private string? _requestedCard;
    private bool _requestedBoard;
    private string? _column;
    private int _generation;
    private bool _moving;

    /// <summary>The boards of one computer.</summary>
    /// <param name="api">Sindri on it.</param>
    /// <param name="address">Where it answers now.</param>
    /// <param name="doors">Where a card leads to outside this tab.</param>
    /// <param name="clock">Times the reads of the shown card.</param>
    /// <param name="snapshots">What this phone kept of the computer, or null.</param>
    internal BoardsViewModel(ISindriApi api, Func<Uri> address, BoardDoors? doors = null, TimeProvider? clock = null, ComputerSnapshots? snapshots = null)
    {
        _snapshots = snapshots ?? ComputerSnapshots.None;
        (_api, _address, _doors, _clock) = (api, address, doors ?? new BoardDoors(static (_, _) => { }, new NeedsYouDoor()), clock ?? TimeProvider.System);
        _taps = new CardTaps(Move, OpenTerminal, _doors.NeedsYou.Open)
        {
            Sheet = OpenCardSheet,
            HandsOff = TurnHandsOff,
            Review = pull => _doors.Review(pull.Repo, pull.Number),
            CanReview = _doors.CanReview,
            Mate = AskMate,
        };
        Panes = new ListDetail(_cards, pages: true) { Drawn = OnDrawn };
        Panes.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ListDetail.ListSpan), StringComparison.Ordinal))
            {
                OnPanes();
            }
        };
        Reload = new PhoneCommand(Load);
        _doors.NeedsYou.Changed = ShowWaiting;   // why: the two tabs are read side by side, so what waits may come after the cards
        if (_snapshots.Read<BoardsSnapshot>() is { } kept)
        {
            (_all, _board, _boardId) = (kept.Boards, kept.Board, kept.Board.Board.Id);
            Kept = PhoneLabels.Kept(PhoneTime.Of(_clock).Past(kept.At));
            Show();
        }
    }

    /// <summary>Gets the shown column's cards as a list with the picked one beside it.</summary>
    public ListDetail Panes { get; }

    /// <summary>Gets the boards to pick from, empty with one board.</summary>
    public IReadOnlyList<PhoneChoice> Boards { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the columns of the board.</summary>
    public IReadOnlyList<PhoneChoice> Columns { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the row of pills: the columns, then the left-behind pill when there is one.</summary>
    public IReadOnlyList<PhoneChoice> Pills { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the cards of the shown column, or of the PRs left behind.</summary>
    public IReadOnlyList<PhoneBoardCard> Cards => _cards;

    /// <summary>Gets a value indicating whether nothing was read yet and a read is under way.</summary>
    public bool IsLoading
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNoBoard));
        }
    }

    /// <summary>Gets the line for a screen with no card, or null.</summary>
    public string? Empty { get; private set => Set(ref field, value); }

    /// <summary>Gets what an empty column says under its line, or null.</summary>
    public string? EmptyHint { get; private set => Set(ref field, value); }

    /// <summary>Gets why the last read failed, or null.</summary>
    public string? Problem
    {
        get;
        private set
        {
            Set(ref field, value);
            Place();
        }
    }

    /// <summary>Gets from when the cards are while they are the ones that this phone kept, else null. Nothing can be changed from those.</summary>
    public string? Kept { get; private set => Set(ref field, value); }

    /// <summary>Gets <see cref="Problem"/> while no card shows: it stands where the board would.</summary>
    public string? ProblemOver => ProblemUnder is null ? Problem : null;

    /// <summary>Gets <see cref="Problem"/> while a card or its page shows: it stands under them, so that none moves under a finger.</summary>
    public string? ProblemUnder => Cards.Count > 0 || Panes.IsGone ? Problem : null;

    /// <summary>Gets what the button that closes a card's page says.</summary>
    public string BackLabel { get; private set => Set(ref field, value); } = "Back";

    /// <summary>Gets what the page of a card that left the column says.</summary>
    public string Gone { get; private set => Set(ref field, value); } = CardLabels.Gone;

    /// <summary>Gets why the last move didn't count.</summary>
    public TapNote Refused { get; } = new();

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <summary>Reads the boards and the shown one.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        var turn = _snapshots.Turn;
        IsLoading = _board is null;
        var listing = _api.ListBoards(_address(), CancellationToken.None);
        var early = Early();   // beside the list, not after it: one round trip less on every read but the first
        var listed = await listing.ConfigureAwait(true);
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
        if (_requestedBoard && !_all.Any(b => string.Equals(b.Id, _boardId, StringComparison.Ordinal)))
        {
            (_requestedBoard, _requestedCard, IsLoading) = (false, null, false);
            Problem = "That board is no longer available.";
            return;
        }

        _requestedBoard = false;
        _boardId = _all.FirstOrDefault(b => string.Equals(b.Id, _boardId, StringComparison.Ordinal))?.Id ?? (_all.Count > 0 ? _all[0].Id : null);
        if (_boardId is null)
        {
            (_board, IsLoading, Problem, Kept) = (null, false, null, null);
            Show();
            return;
        }

        await ReadBoard(_boardId, generation, turn, early).ConfigureAwait(true);
        OpenRequestedCard(generation);
    }

    // The board that shows, asked for before the list says that it is still there.
    private (string Id, Task<Result<BoardsView>> Read)? Early() =>
        _boardId is { } shown ? (shown, _api.GetBoard(_address(), shown, CancellationToken.None)) : null;

    private async Task ReadBoard(string board, int generation, int turn, (string Id, Task<Result<BoardsView>> Read)? early = null)
    {
        var asked = early is { } sent && string.Equals(sent.Id, board, StringComparison.Ordinal) ? sent.Read : _api.GetBoard(_address(), board, CancellationToken.None);
        var read = await asked.ConfigureAwait(true);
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

        _looks.Clear();
        (_board, Problem, Kept) = (read.Value.Board, null, null);
        if (_board is not null)
        {
            _snapshots.Keep(BoardsSnapshot.Of(_clock.GetUtcNow(), _all, _board), turn);
        }

        var before = Shown;
        Show();
        if (before is not null && ReferenceEquals(before, Shown))
        {
            ReadShown();
        }
    }

    private void Show()
    {
        Boards = _all.Count < 2 ? [] : [.. _all.Select(b => new PhoneChoice(b.Name, string.Equals(b.Id, _board?.Board.Id, StringComparison.Ordinal), new PhoneCommand(() => Pick(b.Id))))];
        if (_board is null)
        {
            _cards.Clear();
            Panes.Update();
            ShowGlance(board: null);
            ShowKanban();
            (Columns, Pills, LeftBehind, SourceText, Empty, EmptyHint) = ([], [], null, null, "No board yet. Make one in Sindri on the computer.", null);
            return;
        }

        var columns = _board.Board.Columns ?? [];
        ShowPill(_board);
        _column = columns.Contains(_column, StringComparer.Ordinal) ? _column : FirstOf(columns);
        Columns = [.. columns.Select(c => new PhoneChoice(
            string.Create(CultureInfo.InvariantCulture, $"{c} {In(c).Count}"),
                !_radar && !IsFiltered && string.Equals(c, _column, StringComparison.Ordinal),
                new PhoneCommand(() => Turn(c))))];
        ShowGlance(_board);
        Pills = LeftBehind is null ? Columns : [.. Columns, LeftBehind];
        ShowCards(Listed());
        foreach (var card in _known.Values)
        {
            card.ShowKept(Kept is not null);
        }

        Panes.Update();
        ShowWords();
        ShowKanban();
    }

    // What the page and an empty list say. They follow the list that shows now.
    private void ShowWords()
    {
        BackLabel = IsFiltered ? "Back to results" : _radar ? CardLabels.BackToLeftBehind : $"Back to {_column}";
        Gone = Panes.IsGone ? Gone : GoneNow;
        IsNoMatch = IsFiltered && Cards.Count == 0;
        (Empty, EmptyHint) = Cards.Count > 0 ? (null, null)
            : IsNoMatch ? ($"No card matches \u201c{Query.Trim()}\u201d", "The search looks at titles, issues, pull requests and labels in every column.")
            : _radar ? (Labels.BoardRadarEmpty, null)
            : ($"{_column} is empty", "Cards show here when they move to this column.");
        Place();
    }

    private void Place()
    {
        OnChanged(nameof(HasBoard));
        OnChanged(nameof(HasNoBoard));
        OnChanged(nameof(ProblemOver));
        OnChanged(nameof(ProblemUnder));
    }

    private List<CardFacts> Listed() => IsFiltered ? Found() : _radar ? Left() : _column is null ? [] : In(_column);

    // The column a board opens at.
    private static string? FirstOf(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "In Progress", StringComparison.Ordinal)) ?? (columns.Count > 0 ? columns[0] : null);

    private void ShowCards(List<CardFacts> facts)
    {
        _cards.Follow([.. facts.Select(CardOf)], static c => c.Id);
        foreach (var (card, says) in _cards.Zip(facts))
        {
            card.Show(says);
        }

        ShowWaiting();
    }

    internal Task Pick(string board)
    {
        _requestedCard = null;
        (_boardId, _radar, Gone) = (board, false, CardLabels.Gone);
        EndSearch();
        Panes.Forget();
        return Load();
    }

    private void Turn(string column)
    {
        (_column, _radar, Gone) = (column, false, CardLabels.Gone);
        EndSearch();
        Panes.Forget();
        Show();
    }

    private async Task Move(PhoneBoardCard shown, string column)
    {
        if (_moving || Kept is not null || shown.Facts.Stored is not { } card)
        {
            return;
        }

        _moving = true;
        Refused.Text = null;
        try
        {
            var moved = await _api.MoveBoardCard(_address(), card.Id, column, card.Version, CancellationToken.None).ConfigureAwait(true);
            Refused.Text = moved.IsError ? moved.Error.Message : null;
            Gone = moved.IsError ? GoneNow : CardLabels.Moved(column);
            await Load().ConfigureAwait(true);
        }
        finally
        {
            _moving = false;
        }
    }
}
