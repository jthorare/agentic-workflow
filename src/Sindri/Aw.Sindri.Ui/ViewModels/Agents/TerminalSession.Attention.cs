using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal session (continued): the pane's attention, sent as the socket's `attention` message so Serve captures at the matching rate (boards spec PR 4).</summary>
internal sealed partial class TerminalSession
{
    private TerminalAttention? _attention;
    private TerminalAttention? _attentionSent;

    /// <summary>The pane got or lost the keys, showed or hid: sent once the socket is ready, and again only when it changes.</summary>
    /// <param name="attention">Focused, visible or hidden.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>True when an attention message went out.</returns>
    internal async Task<bool> Attend(TerminalAttention attention, CancellationToken cancellationToken)
    {
        _attention = attention;
        return _ready && _link is { } link && await SendAttention(link, cancellationToken).ConfigureAwait(true);
    }

    // The attention, unless the socket already has it or a send of it is in flight: one `attention` message.
    private async Task<bool> SendAttention(ITerminalLink link, CancellationToken cancellationToken)
    {
        if (_attention is not { } attention || attention == _attentionSent)
        {
            return false;
        }

        _attentionSent = attention;
        if (!await link.Send(TerminalSocketMessages.Attention(attention), cancellationToken).ConfigureAwait(true))
        {
            if (_attentionSent == attention)
            {
                _attentionSent = null;   // the send failed and no later change replaced it: the socket does not have this attention
            }

            return false;
        }

        return true;
    }
}
