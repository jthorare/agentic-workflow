namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The card a link names (<see cref="BoardHubViewModel"/>, continued): opened once its board is read, with the keys for its terminal.</summary>
internal sealed partial class BoardHubViewModel
{
    private (string Board, string Card)? _linked;   // waits for a read of its board; a board or a card the person picks ends the wait

    /// <summary>The linked card whose terminal is to take the keys, until it has them.</summary>
    internal string? KeysFor { get; private set; }

    /// <summary><see cref="KeysFor"/> was set.</summary>
    internal event EventHandler? KeysAsked;

    /// <summary>The linked card was removed, or its board archived.</summary>
    internal event EventHandler? LinkedCardGone;

    /// <summary>Shows a board's card after a new read of it: the board drawn now may still hold a card that was removed meanwhile.</summary>
    /// <param name="board">The board's id.</param>
    /// <param name="card">The card's id.</param>
    internal void OpenLinked(string board, string card)
    {
        ForgetMenuAddCard();
        _linked = (board, card);
        _ = Retry(CancellationToken.None);
    }

    /// <summary>The terminal has the keys.</summary>
    internal void KeysTaken() => KeysFor = null;

    // the board a link names, when it is still listed; else the card is gone and the shown board stays
    private void PickLinked()
    {
        if (_linked is not { } linked)
        {
            return;
        }

        if (Boards.Any(b => string.Equals(b.Id, linked.Board, StringComparison.Ordinal)))
        {
            _board = linked.Board;
        }
        else
        {
            LoseLinked();
        }
    }

    // an answer just arrived, so a card that isn't in it is gone
    private void TakeLinked()
    {
        if (_linked is not { } linked || !string.Equals(_drawn, linked.Board, StringComparison.Ordinal))
        {
            return;
        }

        if (Columns.SelectMany(static c => c.All).FirstOrDefault(c => string.Equals(c.Id, linked.Card, StringComparison.Ordinal)) is not { } card)
        {
            LoseLinked();
            return;
        }

        _linked = null;
        SelectCard(card);
        ShowDetailChatTab();
        KeysFor = card.Id;
        KeysAsked?.Invoke(this, EventArgs.Empty);
    }

    private void LoseLinked()
    {
        _linked = null;
        LinkedCardGone?.Invoke(this, EventArgs.Empty);
    }
}
