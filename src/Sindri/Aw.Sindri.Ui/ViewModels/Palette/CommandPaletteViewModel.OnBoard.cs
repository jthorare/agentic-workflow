namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): Ctrl+Enter, and the line that names the keys.</summary>
internal sealed partial class CommandPaletteViewModel
{
    /// <summary>The keys, in one line at the bottom.</summary>
    public string KeyHints { get; } = Labels.PaletteKeys;

    /// <summary>Ctrl+Enter: shows the card that is, or holds, a work row on its board. A command does nothing.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>True when a card was shown; false leaves the palette open, saying so when the row had no card.</returns>
    internal bool ShowOnBoard(PaletteEntry? entry)
    {
        if (entry?.HeldBy is not { } holds)
        {
            return false;
        }

        if ((entry.Card ?? Cards?.Invoke().FirstOrDefault(holds)) is not { } card)
        {
            (Unread, HasUnread, Announcement) = (Labels.PaletteNotOnBoard, true, Labels.PaletteNotOnBoard);
            return false;
        }

        _remember(entry.Id);
        OpenCard?.Invoke(card);   // the page changes before the close, as for a page's entry
        Close();
        return true;
    }
}
