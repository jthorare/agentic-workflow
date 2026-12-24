namespace Aw.Sindri.Ui.Terminal;

/// <summary>The attention an embedded pane has now.</summary>
/// <param name="attention">Focused, visible or hidden.</param>
internal sealed class TerminalAttentionEventArgs(TerminalAttention attention) : EventArgs
{
    /// <summary>Focused, visible or hidden.</summary>
    internal TerminalAttention Attention { get; } = attention;
}
