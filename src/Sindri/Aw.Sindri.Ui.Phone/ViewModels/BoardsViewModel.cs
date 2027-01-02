using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Boards tab: one board, one column at a time. What was read stays on the screen while the link is gone. The board that showed last is kept for the next
/// start, to look at only, see <see cref="SnapshotCache"/>. A card opens as its own page, beside the list on the open phone.
/// </summary>
internal sealed partial class BoardsViewModel : ObservableObject, IPhoneTab
{
    private readonly ISindriApi _api;
    private readonly Func<Uri> _address;
    private readonly ObservableCollection<PhoneBoardCard> _cards = [];
    private IReadOnlyList<BoardRowView> _all = [];
    private ComposedBoardView? _board;
    private string? _boardId;
    private string? _requestedCard;
    private bool _requestedBoard;
    private string? _column;
    private int _generation;

    /// <summary>The boards of one computer.</summary>
    /// <param name="api">Sindri on it.</param>
    /// <param name="address">Where it answers now.</param>
    /// <param name="doors">Where a card leads to outside this tab.</param>
    /// <param name="clock">Times the reads of the shown card.</param>
    /// <param name="snapshots">What this phone kept of the computer, or null.</param>
    /// <param name="picks">Where the boards that a person opens and stars are kept, or null to forget them with the tab.</param>
    internal BoardsViewModel(ISindriApi api, Func<Uri> address, BoardDoors? doors = null, TimeProvider? clock = null, ComputerSnapshots? snapshots = null,
        KeptPicks? picks = null)
    {
        _picks = picks ?? KeptPicks.InMemory();
        _snapshots = snapshots ?? ComputerSnapshots.None;
        (_api, _address, _doors, _clock) = (api, address, doors ?? new BoardDoors(static (_, _) => { }, new NeedsYouDoor()), clock ?? TimeProvider.System);
        _taps = new CardTaps(Move, OpenTerminal, _doors.NeedsYou.Open)
        {
            Agent = OpenAgent,
            Sheet = OpenCardSheet,
            HandsOff = TurnHandsOff,
            Review = pull => _doors.Review(pull.Repo, pull.Number),
            CanReview = _doors.CanReview,
            Mate = AskMate,
        };
        Panes = new ListDetail(_cards, pages: true) { Drawn = OnDrawn };
        Panes.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ListDetail.ListSpan), StringComparison.Ordinal)
                || string.Equals(e.PropertyName, nameof(ListDetail.IsWide), StringComparison.Ordinal))
            {
                OnPanes();
            }
        };
        Reload = new PhoneCommand(Load);
        _doors.NeedsYou.Refused = ShowRefused;
        _doors.NeedsYou.Changed = ShowWaiting;   // why: the two tabs are read side by side, so what waits may come after the cards
        ShowKept();
    }

    /// <summary>Gets the shown column's cards as a list with the picked one beside it.</summary>
    public ListDetail Panes { get; }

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

    private void Show()
    {
        ShowName();
        if (_board is null)
        {
            _cards.Clear();
            Panes.Update();
            ShowGlance(board: null);
            ShowKanban();
            (Columns, Pills, LeftBehind, SourceText) = ([], [], null, null);
            (Empty, EmptyHint) = (IsLoading ? null : "No board yet. Make one in Sindri on the computer.", null);
            Place();
            return;
        }

        var columns = _board.Board.Columns ?? [];
        ShowPill(_board);
        _column = columns.Contains(_column, StringComparer.Ordinal) ? _column : FirstOf(columns);
        ShowColumns(_board, columns);
        ShowGlance(_board);
        ShowCards(Listed());
        TellCards();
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
        OnChanged(nameof(CanKanban));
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

    private void Turn(string column)
    {
        (_column, _radar, Gone) = (column, false, CardLabels.Gone);
        EndSearch();
        Panes.Forget();
        Show();
    }
}
