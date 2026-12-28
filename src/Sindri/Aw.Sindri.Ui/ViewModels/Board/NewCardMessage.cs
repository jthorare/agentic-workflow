namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the add box makes of a message: the first line is the card's title, the rest its notes (issue 6774).</summary>
/// <param name="Title">The title; empty when the message holds no text.</param>
/// <param name="Notes">The notes, or null when the title says it all.</param>
internal sealed record NewCardMessage(string Title, string? Notes)
{
    // why: the server's limits for a title and for notes
    private const int MaxTitle = 300;

    /// <summary>The most characters a card's notes hold.</summary>
    internal const int MaxNotes = 8_000;

    /// <summary>True when the notes are more than a card holds.</summary>
    public bool TooLong => Notes?.Length > MaxNotes;

    /// <summary>Splits <paramref name="draft"/>.</summary>
    /// <param name="draft">The text of the add box.</param>
    /// <returns>The title and the notes.</returns>
    internal static NewCardMessage Of(string? draft)
    {
        var message = UntrustedText.Block((draft ?? string.Empty).ReplaceLineEndings("\n")).Trim();
        var end = message.IndexOf('\n', StringComparison.Ordinal);
        var first = BoardText.Clean(end < 0 ? message : message[..end]);
        var rest = end < 0 ? string.Empty : message[(end + 1)..].Trim();
        if (first.Length <= MaxTitle)
        {
            return new(first, rest.Length > 0 ? rest : null);
        }

        var word = first.LastIndexOf(' ', MaxTitle);
        return new(first[..(word > 0 ? word : MaxTitle)], message);
    }
}
