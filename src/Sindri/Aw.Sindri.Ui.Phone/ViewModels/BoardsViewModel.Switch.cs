using System.Globalization;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>Going from one board or column to another. A tap shows at once: the board's name, its cards when it was read before, and the column without any read.</content>
internal sealed partial class BoardsViewModel
{
    private readonly RecentBoards _recent = new();
    private readonly Dictionary<string, (int Count, DateTimeOffset At)> _waiting = new(StringComparer.Ordinal);
    private readonly KeptPicks _picks;
    private RecentBoard? _read;        // the shown board as Sindri said it; _board is that with the moves under way
    private DateTimeOffset? _from;     // when the shown board was read, while it is drawn from memory and its fresh read is under way

    /// <summary>Gets the name of the board that shows, or that is being read.</summary>
    public string? BoardName { get; private set => Set(ref field, value); }

    /// <summary>Gets what VoiceOver says of the button with that name.</summary>
    public string? BoardSpoken { get; private set => Set(ref field, value); }

    /// <summary>Gets what shows every board to pick from.</summary>
    public PhoneCommand OpenBoards => field ??= new PhoneCommand(() => ShowSheet(ports => new BoardPickerSheet(
        new BoardPickerPorts(_all, _board?.Board.Id ?? _boardId, _picks, Pick, CanChange ? NewBoard : null, WaitingOf, ReadWaiting), ports)));

    internal Task Pick(string board)
    {
        _requestedCard = null;
        (_radar, Gone) = (false, CardLabels.Gone);
        EndSearch();
        Panes.Forget();
        if (!string.Equals(board, _read?.Id, StringComparison.Ordinal))
        {
            Switch(board);
        }

        return Load();
    }

    // why: nothing of the board before may stay under the new one's name
    private void Switch(string board)
    {
        _boardId = board;
        _read = _recent.Use(board);
        _from = _read?.At;
        (Problem, Kept, IsLoading) = (null, null, _read is null);
        Redraw();
    }

    private void Redraw()
    {
        _board = _read is null ? null : Moved(_read.Board);
        Show();
    }

    private void ShowName()
    {
        BoardName = _board?.Board.Name ?? _all.FirstOrDefault(b => string.Equals(b.Id, _boardId, StringComparison.Ordinal))?.Name;
        BoardSpoken = BoardName is { } name ? string.Create(CultureInfo.InvariantCulture, $"Board {name}, 1 of {_all.Count}. Pick another") : null;
    }

    private void ShowColumns(ComposedBoardView board, IReadOnlyList<string> columns)
    {
        var counts = CountColumns(board);
        var next = columns.Select(c => new PhoneChoice(
            string.Create(CultureInfo.InvariantCulture, $"{c} {counts.GetValueOrDefault(c)}"),
            !_radar && !IsFiltered && string.Equals(c, _column, StringComparison.Ordinal),
            new PhoneCommand(() => Turn(c)))).ToList();
        // why: a read that changes no column keeps the buttons, and so a press that is under way. Equal words lead to the same column
        Columns = SameWords(Columns, next) ? Columns : next;
        var pills = LeftBehind is null ? Columns : [.. Columns, LeftBehind];
        Pills = SameWords(Pills, pills) ? Pills : pills;
    }

    private static bool SameWords(IReadOnlyList<PhoneChoice> one, IReadOnlyList<PhoneChoice> other) =>
        one.Select(static c => (c.Label, c.IsOn)).SequenceEqual(other.Select(static c => (c.Label, c.IsOn)));

    // One look at each card, which makes nothing for it.
    private static Dictionary<string, int> CountColumns(ComposedBoardView board)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var column in (board.Cards ?? []).Select(static c => c.Card.Column)
            .Concat((board.PrOnly ?? []).Select(static c => c.Column))
            .Concat((board.SessionOnly ?? []).Select(static c => c.Column)))
        {
            counts[column] = counts.GetValueOrDefault(column) + 1;
        }

        return counts;
    }

    private int? WaitingOf(string board) => _waiting.TryGetValue(board, out var known) ? known.Count : null;

    private void KeepWaiting(ComposedBoardView board) => _waiting[board.Board.Id] = (
        (board.Cards ?? []).Count(c => !BoardColumnViewModel.IsDoneName(c.Card.Column) && (c.Status?.NeedsYou ?? LookOf(c, CardLook.Of).NeedsYou)),
        _clock.GetUtcNow());

    private async Task ReadWaiting(string board)
    {
        if (_waiting.TryGetValue(board, out var known) && _clock.GetUtcNow() - known.At < ReadPace.GoodFor)
        {
            return;
        }

        var read = await _api.GetBoard(_address(), board, CancellationToken.None).ConfigureAwait(true);
        if (read is { IsError: false, Value.Board: { } there })
        {
            KeepWaiting(there);
        }
    }
}
