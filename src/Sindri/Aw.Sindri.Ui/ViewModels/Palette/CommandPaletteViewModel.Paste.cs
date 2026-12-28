namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): a link pasted outside it opens its card.</summary>
internal sealed partial class CommandPaletteViewModel
{
    // why: no card's link is longer
    private const int LongestLink = 2048;

    /// <summary>
    /// A lone web address that a card of the board in view holds opens that card; several that none stands out from are listed in the palette.
    /// Any other text does nothing.
    /// </summary>
    /// <param name="text">What was pasted, or null.</param>
    internal void PasteLink(string? text)
    {
        var link = text?.Trim() ?? string.Empty;
        if (link.Length > LongestLink || !IsLink(link) || link.Any(char.IsWhiteSpace))
        {
            return;
        }

        var repo = BoardRepo?.Invoke();
        var (card, why) = Holder(held => Linked(held, link, repo));
        if (card is not null)
        {
            OpenCard?.Invoke(card);
        }
        else if (string.Equals(why, Labels.PaletteManyCards, StringComparison.Ordinal))
        {
            Open();
            Query = link;
        }
    }
}
