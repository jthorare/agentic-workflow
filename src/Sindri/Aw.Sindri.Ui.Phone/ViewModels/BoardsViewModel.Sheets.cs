namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The sheets over the board, and the buttons of a card that lead out of the tab.</content>
internal sealed partial class BoardsViewModel
{
    /// <summary>Gets the sheet that lies over the board, or null. It stays while the link is away, with what was typed.</summary>
    public BoardSheet? Sheet
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNoSheet));
        }
    }

    /// <summary>Gets the first read of the shown sheet, for a test to await.</summary>
    internal Task SheetRead { get; private set; } = Task.CompletedTask;

    public bool HasNoSheet => Sheet is null;

    /// <summary>Gets a value indicating whether a board shows, so that there is something to do with it.</summary>
    public bool HasBoard => _board is not null;

    /// <summary>Gets a value indicating whether the boards were read and there is none.</summary>
    public bool HasNoBoard => _board is null && !IsLoading && Problem is null;

    public PhoneCommand AddCard => field ??= new PhoneCommand(() =>
    {
        if (_board?.Board is { } board)
        {
            Present(ports => new AddCardSheet(board, _column, ports));
        }
    });

    public PhoneCommand NewBoard => field ??= new PhoneCommand(() => Present(ports => new NewBoardSheet(Pick, ports)));

    public PhoneCommand Settings => field ??= new PhoneCommand(() =>
    {
        if (_board?.Board is { } board)
        {
            Present(ports => new BoardSettingsSheet(board, ports));
        }
    });

    public PhoneCommand Past => field ??= new PhoneCommand(() =>
    {
        if (_board?.Board is { } board)
        {
            Present(ports => new PastCardsSheet(board, ports));
        }
    });

    public PhoneCommand More => field ??= new PhoneCommand(() => Present(ports => new BoardMenuSheet(
        "Board",
        [
            new("Search cards", IsOn: false, new PhoneCommand(SearchFromSheet)), new("Add card", IsOn: false, AddCard),
            new("Board settings", IsOn: false, Settings), new("Removed and finished cards", IsOn: false, Past), new("New board", IsOn: false, NewBoard),
        ], ports)));

    private void SearchFromSheet()
    {
        CloseSheet();
        IsSearching = true;
    }

    /// <summary>Takes the sheet off. What it read or changed is read again with the rules.</summary>
    internal void CloseSheet()
    {
        var was = Sheet;
        Sheet = null;
        was?.Closed();
        if (was is BoardSettingsSheet)
        {
            _rulesOf = null;
            ShowKanban();
        }
    }

    private void Present(Func<BoardSheetPorts, BoardSheet> make)
    {
        if (CanChange)   // why: these sheets can lead to a write, and a kept board may say what is no longer so
        {
            ShowSheet(make);
        }
    }

    private void ShowSheet(Func<BoardSheetPorts, BoardSheet> make)
    {
        Sheet?.Closed();

        // why: a late answer of a sheet that was closed must not close the one that shows now
        BoardSheet? mine = null;
        mine = make(new BoardSheetPorts(_api, _address, _doors.Gate, _doors.Explain, Load, () =>
        {
            if (ReferenceEquals(mine, Sheet))
            {
                CloseSheet();
            }
        }));
        Sheet = mine;
        SheetRead = mine.Load();
    }

    private void OpenCardSheet(PhoneBoardCard card, CardSheetKind kind) => Present(ports => kind switch
    {
        CardSheetKind.Edit => new EditCardSheet(card, ports),
        CardSheetKind.Link => new LinkCardSheet(card, _board?.Board.Repo, ports),
        CardSheetKind.Proof => new CardProofSheet(card, ports),
        CardSheetKind.Merge => new CardMergeSheet(card, ports),
        CardSheetKind.Move => BoardMenuSheet.Moves(card, ports),
        CardSheetKind.Remove => new RemoveCardSheet(card, ports),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, message: null),
    });

    private async Task TurnHandsOff(PhoneBoardCard shown)
    {
        if (!CanChange || shown.Facts.Stored is not { } card)
        {
            return;
        }

        Refused.Text = null;
        var turned = await _api.SetBoardCardHandsOff(_address(), card.Id, !card.HandsOff, card.Version, CancellationToken.None).ConfigureAwait(true);
        Refused.Text = turned.IsError ? _doors.Explain(turned.Error) : null;
        await Load().ConfigureAwait(true);
    }

    // why: the Mate finds the card by its id, and the person goes on with the sentence
    private void AskMate(PhoneBoardCard card) =>
        _doors.Mate(new MatePromptContext($"About the card “{card.Title}” ({card.Id}): ", _boardId, card.Id));
}
