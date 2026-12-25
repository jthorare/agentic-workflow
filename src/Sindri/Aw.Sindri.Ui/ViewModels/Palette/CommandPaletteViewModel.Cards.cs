using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The command palette (<see cref="CommandPaletteViewModel"/>, continued): the board cards a number finds (issue 6445).</summary>
internal sealed partial class CommandPaletteViewModel
{
    /// <summary>The cards the board holds now; null leaves the Cards section out.</summary>
    internal Func<IReadOnlyList<BoardCardViewModel>>? Cards { get; init; }

    /// <summary>Shows a card on its board; a card's entry runs it.</summary>
    internal Action<BoardCardViewModel>? OpenCard { get; init; }

    private bool RunsCard(PaletteEntry entry)
    {
        if (entry.Card is not { } card)
        {
            return false;
        }

        OpenCard?.Invoke(card);   // the page changes before the close, as for a page's entry
        Close();
        return true;
    }

    // why: only a query with a digit: a card is looked for by its number or key, and words would list the whole board over the commands
    private IEnumerable<PaletteSection> CardSection(string query)
    {
        if (Cards is null || !query.Any(char.IsAsciiDigit))
        {
            return [];
        }

        PaletteEntry[] found = [.. Cards().Where(card => Numbered(card, query)).Select(static card => PaletteEntry.ForCard(card))];
        return found.Length == 0 ? [] : [new PaletteSection(Labels.PaletteCards, found)];
    }

    private static bool Numbered(BoardCardViewModel card, string query) =>
        card.IssueKey.Contains(query, StringComparison.OrdinalIgnoreCase)
        || card.DisplayIssueTag.Contains(query, StringComparison.OrdinalIgnoreCase)
        || card.PrNumberText.Contains(query, StringComparison.OrdinalIgnoreCase);
}
