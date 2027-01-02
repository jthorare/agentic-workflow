using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Every board of the computer: the favorites, the ones opened last, then the rest. Sindri says how many cards wait only with a whole board, so while the picker
/// is open the boards that weren't counted lately are read one after the other.
/// </summary>
internal sealed class BoardPickerSheet : BoardSheet
{
    private readonly BoardPickerPorts _boards;
    private bool _gone;

    /// <summary>The picker.</summary>
    /// <param name="boards">The boards and what a tap does.</param>
    /// <param name="ports">What every sheet works with.</param>
    internal BoardPickerSheet(BoardPickerPorts boards, BoardSheetPorts ports)
        : base("Boards", ports)
    {
        _boards = boards;
        Show();
    }

    /// <summary>Gets or sets what a board's name must hold: each word, in any order.</summary>
    public string Query
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            Show();
        }
    } = string.Empty;

    public IReadOnlyList<BoardPickGroup> Groups { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the line for a search that finds nothing, or null.</summary>
    public string? Empty { get; private set => Set(ref field, value); }

    public PhoneCommand? New => _boards.New;

    /// <summary>The picker left the screen: no further board is read.</summary>
    internal override void Closed() => _gone = true;

    /// <inheritdoc />
    internal override async Task Load()
    {
        var picks = _boards.Picks.Read();
        // why: the boards a person uses are counted before the ones they don't. A kept id may be of a board that is gone
        foreach (var id in picks.Favorites.Concat(picks.Recent).Concat(_boards.Boards.Select(static b => b.Id)).Distinct(StringComparer.Ordinal)
            .Where(id => _boards.Boards.Any(b => Same(b.Id, id))).ToList())
        {
            if (_gone)
            {
                return;
            }

            await _boards.ReadWaiting(id).ConfigureAwait(true);
            foreach (var row in Groups.SelectMany(static g => g.Rows).Where(r => Same(r.Id, id)))
            {
                row.ShowWaiting(_boards.Waiting(id));
            }
        }
    }

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.Ordinal);

    private void Show()
    {
        var picks = _boards.Picks.Read();
        var words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = _boards.Boards.Where(b => Array.TrueForAll(words, w => b.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        var favorites = Of(picks.Favorites, found);
        var recent = Of(picks.Recent, found).Except(favorites).ToList();
        Groups =
        [
            .. new[]
            {
                Group("Favorites", favorites, picks),
                Group("Recent", recent, picks),
                Group("All boards", [.. found.Except(favorites).Except(recent)], picks),
            }.Where(static g => g.Rows.Count > 0),
        ];
        Empty = found.Count == 0 && words.Length > 0 ? $"No board matches “{Query.Trim()}”" : null;
    }

    private static List<BoardRowView> Of(IReadOnlyList<string> ids, List<BoardRowView> boards) =>
        [.. ids.Select(id => boards.Find(b => Same(b.Id, id))).OfType<BoardRowView>()];

    private BoardPickGroup Group(string name, List<BoardRowView> boards, BoardPicks picks) => new(name, [.. boards.Select(b => Row(b, picks))]);

    private BoardPickRow Row(BoardRowView board, BoardPicks picks)
    {
        var id = board.Id;
        var isOn = _boards.Shown is { } shown && Same(shown, id);
        var row = new BoardPickRow(id, board.Name, isOn, new PhoneCommand(() => Open(id)), new PhoneCommand(() => Star(id)))
        {
            IsStarred = picks.Favorites.Contains(id, StringComparer.Ordinal),
        };
        row.ShowWaiting(_boards.Waiting(id));
        return row;
    }

    private Task Open(string id)
    {
        Leave();
        return _boards.Pick(id);
    }

    private void Star(string id)
    {
        _boards.Picks.Keep(_boards.Picks.Read().Starred(id));
        Show();
    }
}
