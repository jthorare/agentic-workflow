namespace Aw.Sindri.Ui.Terminal;

/// <summary>
/// How much attention an embedded pane has (boards spec PR 4), as the socket's `attention` message names it: Serve captures a focused pane 15 times a second,
/// a visible one 5 times, and a hidden one not at all.
/// </summary>
internal enum TerminalAttention
{
    /// <summary>The pane has the keys.</summary>
    Focused,

    /// <summary>The pane is on screen without the keys.</summary>
    Visible,

    /// <summary>The pane is off screen, or not shown.</summary>
    Hidden,
}
