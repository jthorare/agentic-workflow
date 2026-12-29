using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The Boards tab: one board, one column at a time. What was read stays on the screen while the link is gone. Nothing is kept on disk. A move is sent once per
/// tap, and the board is read again whatever came back. A card opens as its own page, beside the list on the open phone.
/// </summary>
internal sealed partial class BoardsViewModel : ObservableObject, IPhoneTab, IDisposable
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
    private bool _gone;
    private DateTimeOffset? _readAt;
    private bool _stale;   // the link was lost since the last read that worked

    /// <summary>The boards of one computer.</summary>
    /// <param name="api">Sindri on it.</param>
    /// <param name="address">Where it answers now.</param>
    /// <param name="doors">Where a card leads to outside this tab.</param>
    /// <param name="clock">Times the reads of the shown card.</param>
    internal BoardsViewModel(ISindriApi api, Func<Uri> address, BoardDoors? doors = null, TimeProvider? clock = null)
    {
        (_api, _address, _doors, _clock) = (api, address, doors ?? new BoardDoors(static (_, _) => { }, new NeedsYouDoor()), clock ?? TimeProvider.System);
        _taps = new CardTaps(Move, OpenTerminal, _doors.NeedsYou.Open);
        Panes = new ListDetail(_cards, pages: true) { Drawn = OnDrawn };
        Reload = new PhoneCommand(Load);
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
    public bool IsLoading { get; private set => Set(ref field, value); }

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
            Date();
            Place();
        }
    }

    /// <summary>Gets <see cref="Problem"/> while no card shows: it stands where the board would.</summary>
    public string? ProblemOver => ProblemUnder is null ? Problem : null;

    /// <summary>Gets <see cref="Problem"/> while a card or its page shows: it stands under them, so that none moves under a finger.</summary>
    public string? ProblemUnder => Cards.Count > 0 || Panes.IsGone ? Problem : null;

    /// <summary>Gets the line that says from when the board is, after a lost link or a failed read; else null.</summary>
    public string? Old { get; private set => Set(ref field, value); }

    /// <summary>Gets what the button that closes a card's page says.</summary>
    public string BackLabel { get; private set => Set(ref field, value); } = "Back";

    /// <summary>Gets what the page of a card that left the column says.</summary>
    public string Gone { get; private set => Set(ref field, value); } = CardLabels.Gone;

    /// <summary>Gets why the last move didn't count.</summary>
    public TapNote Refused { get; } = new();

    /// <summary>Gets what reads again.</summary>
    public PhoneCommand Reload { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        _gone = true;
        ((IPhoneTab)this).Shown(on: false);
        foreach (var card in _known.Values)
        {
            card.Talk?.LetGo();
        }
    }

    bool IPhoneTab.HoldsText => _known.Values.Any(static c => c.Talk is { Draft.Length: > 0 });

    /// <summary>Gets the words of a page that has nothing to show yet.</summary>
    public string LoadingLine { get; private set => Set(ref field, value); } = PhoneLabels.LoadingPage;

    void IPhoneTab.LinkGaveUp() => LoadingLine = PhoneLabels.WaitingForLink;

    void IPhoneTab.LinkLost()
    {
        _stale = true;
        Date();
    }

    /// <summary>Reads the boards and the shown one.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        (IsLoading, LoadingLine) = (_board is null, PhoneLabels.LoadingPage);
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
        _boardId = _all.FirstOrDefault(b => string.Equals(b.Id, _boardId, StringComparison.Ordinal))?.Id ?? (_all.Count > 0 ? _all[0].Id : null);
        if (_boardId is null)
        {
            (_readAt, _stale) = (_clock.GetUtcNow(), false);
            (_board, IsLoading, Problem) = (null, false, null);
            Show();
            return;
        }

        await ReadBoard(_boardId, generation, early).ConfigureAwait(true);
    }

    // The board that shows, asked for before the list says that it is still there.
    private (string Id, Task<Result<BoardsView>> Read)? Early() =>
        _boardId is { } shown ? (shown, _api.GetBoard(_address(), shown, CancellationToken.None)) : null;

    private async Task ReadBoard(string board, int generation, (string Id, Task<Result<BoardsView>> Read)? early = null)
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

        (_readAt, _stale) = (_clock.GetUtcNow(), false);
        (_board, Problem) = (read.Value.Board, null);
        var before = Shown;
        Show();
        if (before is not null && ReferenceEquals(before, Shown))
        {
            ReadShown();
        }
    }

    private void Place()
    {
        OnChanged(nameof(ProblemOver));
        OnChanged(nameof(ProblemUnder));
    }

    private void Date() => Old = (_stale || Problem is not null) && _readAt is { } at
        ? CardLabels.LastRead(_clock, at)
        : null;

    private void Show()
    {
        Boards = _all.Count < 2 ? [] : [.. _all.Select(BoardChoiceOf)];
        if (_board is null)
        {
            _cards.Clear();
            Panes.Update();
            (Columns, Pills, LeftBehind, SourceText, Empty, EmptyHint) = ([], [], null, null, "No board yet. Make one in Sindri on the computer.", null);
            return;
        }

        var columns = _board.Board.Columns ?? [];
        ShowPill(_board);
        _column = columns.Contains(_column, StringComparer.Ordinal) ? _column : FirstOf(columns);
        Columns = [.. columns.Select(c => new PhoneChoice(
            string.Create(CultureInfo.InvariantCulture, $"{c} {CountIn(c)}"), !_radar && string.Equals(c, _column, StringComparison.Ordinal), new PhoneCommand(() => Turn(c))))];
        Pills = LeftBehind is null ? Columns : [.. Columns, LeftBehind];
        ShowCards(Listed());
        Panes.Update();
        ShowWords();
    }

    // The icon stands before the name. Where two names look the same, the repo follows the name, as on the desktop, and the icon is spoken too.
    private PhoneChoice BoardChoiceOf(BoardRowView row)
    {
        var icon = BoardText.CleanIcon(row.Icon);
        var name = NameOf(row);
        var shared = _all.Count(b => string.Equals(NameOf(b), name, StringComparison.Ordinal)) > 1;
        if (shared && BoardText.Clean(row.Repo) is { Length: > 0 } repo)
        {
            name += " · " + repo;
        }

        return new PhoneChoice(icon.Length > 0 ? $"{icon} {name}" : name, string.Equals(row.Id, _board?.Board.Id, StringComparison.Ordinal), new PhoneCommand(() => Pick(row.Id)))
        {
            Spoken = shared && icon.Length > 0 ? $"{name}, {icon}" : name,
        };
    }

    // The board's name as it may be drawn, or its id when nothing in the name can be seen.
    private static string NameOf(BoardRowView row) => BoardText.Clean(row.Name) is { Length: > 0 } clean ? clean : row.Id;

    // What the page and an empty list say. They follow the list that shows now.
    private void ShowWords()
    {
        BackLabel = _radar ? CardLabels.BackToLeftBehind : $"Back to {_column}";
        Gone = Panes.IsGone ? Gone : GoneNow;
        (Empty, EmptyHint) = Cards.Count > 0 ? (null, null) : _radar ? (Labels.BoardRadarEmpty, null) : ($"{_column} is empty", "Cards show here when they move to this column.");
        Place();
    }

    private List<CardFacts> Listed() => _radar ? Left() : _column is null ? [] : In(_column);

    // The column a board opens at.
    private static string? FirstOf(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "In Progress", StringComparison.Ordinal)) ?? (columns.Count > 0 ? columns[0] : null);

    private void ShowCards(List<CardFacts> facts)
    {
        _cards.Follow([.. facts.Select(CardOf)], static c => c.Id);
        foreach (var (card, says) in _cards.Zip(facts))
        {
            card.Show(says);
            card.ShowWaiting(_doors.NeedsYou.Find(says.Run, says.Decisions));
        }
    }

    private Task Pick(string board)
    {
        (_boardId, _radar, Gone) = (board, false, CardLabels.Gone);
        Panes.Forget();
        return Load();
    }

    private void Turn(string column)
    {
        (_column, _radar, Gone) = (column, false, CardLabels.Gone);
        Panes.Forget();
        Show();
    }

    private async Task Move(PhoneBoardCard shown, string column)
    {
        if (_moving || shown.Facts.Stored is not { } card)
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
