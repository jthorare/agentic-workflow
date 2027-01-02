using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The columns view: every column side by side, on the open phone only. Folding the phone shows the list with the same card, and opening it the columns again.</content>
internal sealed partial class BoardsViewModel
{
    private readonly Dictionary<string, PhoneKanbanCard> _placed = new(StringComparer.Ordinal);
    private string? _rulesOf;
    private bool _wantsKanban;
    private IReadOnlyList<BoardBindingRowView> _rules = [];

    /// <summary>Gets a value indicating whether the phone is wide enough for the columns side by side.</summary>
    public bool CanKanban => Panes.IsWide && _board is not null;

    /// <summary>Gets a value indicating whether the columns show side by side.</summary>
    public bool ShowsKanban => _wantsKanban && CanKanban;

    /// <summary>Gets a value indicating whether the board's buttons stand over both sides.</summary>
    public bool PillsOver => Panes.IsSplit || ShowsKanban;

    /// <summary>Gets a value indicating whether the list shows.</summary>
    public bool ShowsList => Panes.ShowsRows && !ShowsKanban;

    /// <summary>Gets a value indicating whether a card's page shows.</summary>
    public bool ShowsCard => Panes.ShowsItem && !ShowsKanban;

    /// <summary>Gets what the button between the two views says.</summary>
    public string KanbanLabel => ShowsKanban ? "List view" : "Columns view";

    public IReadOnlyList<PhoneKanbanColumn> Kanban { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets why the rules of the columns aren't there, or null.</summary>
    public string? RulesProblem { get; private set => Set(ref field, value); }

    /// <summary>Gets what reads the rules again.</summary>
    public PhoneCommand ReloadRules => field ??= new PhoneCommand(ReadRules);

    public PhoneCommand ToggleKanban => field ??= new PhoneCommand(() => TurnKanban(!ShowsKanban));

    private void TurnKanban(bool on)
    {
        _wantsKanban = on;
        Show();
        ShowViews();
        ReadShown();
    }

    // Folding and unfolding goes through the list, which says so.
    private void OnPanes()
    {
        ShowViews();
        if (ShowsKanban && Kanban.Count == 0)
        {
            ShowKanban();
        }
    }

    private void ShowViews()
    {
        foreach (var name in (string[])[nameof(CanKanban), nameof(ShowsKanban), nameof(PillsOver), nameof(ShowsList), nameof(ShowsCard), nameof(KanbanLabel)])
        {
            OnChanged(name);
        }

        TellUnderName();
    }

    private void ShowKanban()
    {
        if (!ShowsKanban || _board is not { } board)
        {
            Kanban = [];
            return;
        }

        var names = board.Board.Columns ?? [];
        if (!names.SequenceEqual(Kanban.Select(static c => c.Name), StringComparer.Ordinal))
        {
            Kanban = [.. names.Select(static n => new PhoneKanbanColumn(n))];
        }

        foreach (var column in Kanban)
        {
            column.Show([.. In(column.Name).Where(Matches).Select(Placed)], IsSearching && Query.Length > 0 ? "No match here" : "No cards here");
        }

        ShowRules();
        if (!string.Equals(_rulesOf, board.Board.Id, StringComparison.Ordinal))
        {
            _ = ReloadRules.Run();
        }
    }

    private PhoneKanbanCard Placed(CardFacts facts)
    {
        var card = CardOf(facts);
        card.Show(facts);
        if (!_placed.TryGetValue(facts.Id, out var placed))
        {
            _placed[facts.Id] = placed = new PhoneKanbanCard(card, OpenPlaced);
        }

        placed.IsOn = string.Equals(facts.Id, Panes.Picked?.Id, StringComparison.Ordinal);
        return placed;
    }

    // A tapped card shows beside its own column's list. "Columns view" goes back.
    private void OpenPlaced(PhoneBoardCard card)
    {
        _wantsKanban = false;
        if (_board is { } board && ColumnOf(board, card.Id) is { } column)
        {
            EndSearch();
            Turn(column);
        }

        ShowViews();
        Panes.Seek(card.Id);
    }

    private async Task ReadRules()
    {
        // why: a kept board shows before there is a link; the fresh one asks again
        if (!CanChange || _boardId is not { } board)
        {
            return;
        }

        _rulesOf = board;
        var read = await _api.ListBoardBindings(_address(), board, CancellationToken.None).ConfigureAwait(true);
        if (!string.Equals(board, _boardId, StringComparison.Ordinal))
        {
            return;
        }

        RulesProblem = read.IsError ? $"What runs in each column couldn't be read: {read.Error.Message}" : null;
        _rules = read.IsError ? [] : BoardRules.Of(read.Value);
        ShowRules();
    }

    private void ShowRules()
    {
        foreach (var column in Kanban)
        {
            column.ShowRules([.. _rules
                .Where(r => string.Equals(r.Board, _boardId, StringComparison.Ordinal) && string.Equals(r.Column, column.Name, StringComparison.Ordinal))
                .Select(BoardRules.Line)]);
        }
    }
}
