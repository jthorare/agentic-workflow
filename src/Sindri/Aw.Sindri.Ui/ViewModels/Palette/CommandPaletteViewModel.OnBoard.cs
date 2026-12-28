using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>The command palette (<see cref="CommandPaletteViewModel"/>, continued; issue 6088): Ctrl+Enter, and the line that names the keys.</summary>
internal sealed partial class CommandPaletteViewModel
{
    /// <summary>The keys as one line, the accessible name of the bottom row.</summary>
    public string KeyHints { get; } = Labels.PaletteKeys;

    /// <summary>The key caps and their words, in order.</summary>
    public IReadOnlyList<PaletteKeyHint> Keys { get; } =
    [
        new(Labels.PaletteEnterKey, Labels.PaletteEnterDoes),
        new(Labels.PaletteBoardKey, Labels.PaletteBoardDoes),
        new(Labels.PaletteEscKey, Labels.PaletteEscDoes),
    ];

    /// <summary>Why the last Ctrl+Enter showed nothing; empty otherwise. It goes when the selection moves.</summary>
    public string Notice
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasNotice));
        }
    } = string.Empty;

    /// <summary>True while there is such a line.</summary>
    public bool HasNotice => Notice.Length > 0;

    /// <summary>Ctrl+Enter: shows the card that is, or holds, a work row on its board. A command does nothing.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>True when a card was shown; false leaves the palette open, saying why.</returns>
    internal bool ShowOnBoard(PaletteEntry? entry)
    {
        if (entry?.HeldBy is not { } holds)
        {
            return false;
        }

        var (card, why) = entry.Card is { } own ? (own, string.Empty) : Holder(holds);
        if (card is null)
        {
            Notice = why;
            Say(why);
            return false;
        }

        _remember(entry.Id);
        OpenCard?.Invoke(card);   // the page changes before the close, as for a page's entry
        Close();
        return true;
    }

    // Of several cards that hold a row, the one whose agent is starting or at work, else the one with a session; never the leftmost by chance.
    private (BoardCardViewModel? Card, string Why) Holder(Func<BoardCardViewModel, bool> holds)
    {
        if (CardBoard?.Invoke() is null)
        {
            return (null, Labels.PaletteNoBoard);
        }

        BoardCardViewModel[] held = [.. Cards?.Invoke().Where(holds) ?? []];
        if (held.Length > 1)
        {
            BoardCardViewModel[] working = [.. held.Where(static card => card.IsWorking)];
            held = working.Length > 0 ? working : [.. held.Where(static card => card.SessionCount > 0)];
            return held.Length == 1 ? (held[0], string.Empty) : (null, Labels.PaletteManyCards);
        }

        return held.Length == 1 ? (held[0], string.Empty) : (null, Labels.PaletteNotOnBoard);
    }

    // the same words twice are still said twice: the region rests on a neutral text in between
    private void Say(string text)
    {
        if (string.Equals(Announcement, text, StringComparison.Ordinal))
        {
            IsAnnouncing = false;
            Announcement = Labels.Palette;
            IsAnnouncing = true;
        }

        Announcement = text;
    }
}
