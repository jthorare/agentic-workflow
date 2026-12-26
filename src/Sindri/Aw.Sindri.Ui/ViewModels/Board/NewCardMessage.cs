namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the add box makes of a message: the first line is the card's title, the rest its notes (issue 6774).</summary>
/// <param name="Title">The title; empty when the message holds no text.</param>
/// <param name="Notes">The notes, or null when the title says it all.</param>
/// <param name="Text">The whole message.</param>
/// <param name="Start">Whether the person asked for the agent to start right away.</param>
internal sealed record NewCardMessage(string Title, string? Notes, string Text, bool Start)
{
    // why: the server's limits for a title, for notes and for the text of one wake
    private const int MaxTitle = 300;
    private const int MaxNotes = 8_000;
    private const int MaxText = 4_000;

    /// <summary>True when the notes are more than a card holds.</summary>
    public bool TooLong => Notes?.Length > MaxNotes;

    /// <summary>True when one wake can carry the whole message.</summary>
    public bool FitsOneWake => Text.Length <= MaxText;

    /// <summary>What a Start sends; only right for a message that fits one wake or is in the card's notes.</summary>
    public string WakeText => FitsOneWake ? Text : Labels.BoardReadTheNotes;

    /// <summary>Splits <paramref name="draft"/>.</summary>
    /// <param name="draft">The text of the add box.</param>
    /// <param name="start">Whether the person asked for the agent to start right away.</param>
    /// <returns>The title, the notes and the message.</returns>
    internal static NewCardMessage Of(string? draft, bool start)
    {
        var message = UntrustedText.Block((draft ?? string.Empty).ReplaceLineEndings("\n")).Trim();
        var end = message.IndexOf('\n', StringComparison.Ordinal);
        var first = BoardText.Clean(end < 0 ? message : message[..end]);
        var rest = end < 0 ? string.Empty : message[(end + 1)..].Trim();
        if (first.Length <= MaxTitle)
        {
            return new(first, rest.Length > 0 ? rest : null, message, start);
        }

        var word = first.LastIndexOf(' ', MaxTitle);
        return new(first[..(word > 0 ? word : MaxTitle)], message, message, start);
    }
}
