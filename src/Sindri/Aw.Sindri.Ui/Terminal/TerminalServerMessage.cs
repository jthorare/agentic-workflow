namespace Aw.Sindri.Ui.Terminal;

/// <summary>One server message, read.</summary>
/// <param name="Kind">Which message.</param>
/// <param name="Rows">A frame's ANSI lines; empty for the others.</param>
/// <param name="Status">A frame's cursor, size and pane state; unknown for the others.</param>
/// <param name="Seq">A frame's sequence number.</param>
internal sealed record TerminalServerMessage(TerminalServerKind Kind, IReadOnlyList<string> Rows, TerminalStatus Status, int Seq)
{
    /// <summary>True for a `ready` that names a read-only preview (a Rex block Sindri may not type into); false for every other message.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>On a `ready`: true when Sindri launched the session, false for one the owner opened; null when the message does not say (teams seam 7).</summary>
    public bool? StartedBySindri { get; init; }

    /// <summary>On a `ready`: false when a `size` message never changes the session's size; null when the message does not say (teams seam 7).</summary>
    public bool? Resizable { get; init; }
}
