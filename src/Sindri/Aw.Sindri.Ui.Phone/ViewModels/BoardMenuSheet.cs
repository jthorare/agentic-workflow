namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A short list of things to tap: what a person does less often with a board, or the columns a card can move to.</summary>
internal sealed class BoardMenuSheet(string title, IReadOnlyList<PhoneChoice> rows, BoardSheetPorts ports) : BoardSheet(title, ports)
{
    public IReadOnlyList<PhoneChoice> Rows { get; } = rows;

    /// <summary>The columns of a card. A tap takes the sheet off, so that the card's page shows what became of the move.</summary>
    /// <param name="card">The card.</param>
    /// <param name="ports">What the sheet works with.</param>
    /// <returns>The sheet.</returns>
    internal static BoardMenuSheet Moves(PhoneBoardCard card, BoardSheetPorts ports) => new(
        "Move to",
        [
            .. card.Moves.Select(move => new PhoneChoice(move.Label, IsOn: false, new PhoneCommand(() =>
            {
                ports.Close();
                return move.Open.Run();
            }))),
        ],
        ports);
}
