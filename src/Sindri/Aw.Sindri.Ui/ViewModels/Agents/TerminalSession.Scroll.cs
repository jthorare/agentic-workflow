using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>Scrolling on an open terminal socket (<see cref="TerminalSession"/>, continued): keyboard page scroll and pointer wheel/trackpad scroll.</summary>
internal sealed partial class TerminalSession
{
    // Serve turns one `wheel` message into at most 5 arrow keys, or one mouse tick for each 3 lines (TmuxTerminalPaneSource.Scroll.cs). Messages of 3 lines go through
    // whole either way. The limit keeps a hard flick from queueing more than the pane's program can follow.
    private const int WheelMessageLines = 3;
    private const int MaxWheelMessages = 5;

    /// <summary>
    /// Shift+PageUp (pages 1) or Shift+PageDown (pages -1): one screen further back or towards live, as one `scroll` message on the normal screen,
    /// or PageUp/PageDown keys on the alternate screen. On the normal screen the offset is clamped to 0..the history the last frame named, so PageDown
    /// stops at live and PageUp past the oldest row sends nothing.
    /// </summary>
    /// <param name="pages">Screens to move: positive back, negative towards live.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>True when a scroll or key message went out; false when the offset would not change or the socket is down.</returns>
    internal async Task<bool> ScrollPage(int pages, CancellationToken cancellationToken)
    {
        if (pages == 0 || _link is not { } link)
        {
            return false;
        }

        if (_alt)
        {
            return await SendPageKeys(link, pages, cancellationToken).ConfigureAwait(true);
        }

        var back = Math.Clamp(Back + (pages * _height), 0, _hist);   // the socket table: the client maps Shift+PageUp to back + h
        if (back == Back)
        {
            return false;
        }

        SetBack(back);
        return await link.Send(TerminalSocketMessages.Scroll(back), cancellationToken).ConfigureAwait(true);
    }

    /// <summary>
    /// Mouse wheel or trackpad scroll: positive <paramref name="lines"/> scrolls up / back into history, negative scrolls down / towards live.
    /// On the normal screen with scrollback history, updates <see cref="Back"/> by <paramref name="lines"/> and sends a `scroll` message.
    /// On the alternate screen (or when history is empty so the pane may be handling mouse input), forwards `wheel` messages of at most 3 lines to Serve.
    /// </summary>
    /// <param name="lines">Signed line delta: positive up / back, negative down / towards live.</param>
    /// <param name="col">1-based pointer column, or 0 when unknown.</param>
    /// <param name="row">1-based pointer row, or 0 when unknown.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>True when a scroll or wheel message went out; false when nothing changed or the socket is down.</returns>
    internal async Task<bool> ScrollWheel(int lines, int col, int row, CancellationToken cancellationToken)
    {
        if (lines == 0 || _link is not { } link)
        {
            return false;
        }

        if (!_alt && _hist > 0)
        {
            var back = Math.Clamp(Back + lines, 0, _hist);
            if (back == Back)
            {
                return false;
            }

            SetBack(back);
            return await link.Send(TerminalSocketMessages.Scroll(back), cancellationToken).ConfigureAwait(true);
        }

        return await SendWheel(link, lines, (col, row), cancellationToken).ConfigureAwait(true);
    }

    private static async Task<bool> SendWheel(ITerminalLink link, int lines, (int Col, int Row) at, CancellationToken cancellationToken)
    {
        var left = Math.Clamp(lines, -WheelMessageLines * MaxWheelMessages, WheelMessageLines * MaxWheelMessages);
        while (left != 0)
        {
            var part = Math.Clamp(left, -WheelMessageLines, WheelMessageLines);
            if (!await link.Send(TerminalSocketMessages.Wheel(part, at.Col, at.Row), cancellationToken).ConfigureAwait(true))
            {
                return false;
            }

            left -= part;
        }

        return true;
    }

    private static async Task<bool> SendPageKeys(ITerminalLink link, int pages, CancellationToken cancellationToken)
    {
        var key = TerminalSocketMessages.Key(pages > 0 ? "PageUp" : "PageDown");
        var count = Math.Clamp(Math.Abs(pages), 1, 5);
        var sent = false;
        for (var i = 0; i < count; i++)
        {
            if (!await link.Send(key, cancellationToken).ConfigureAwait(true))
            {
                return sent;
            }

            sent = true;
        }

        return sent;
    }

    // The offset the pane shows; the view's "Scrolled back" line follows it.
    private void SetBack(int back)
    {
        Back = back;
        view.ScrolledBack(back);
    }
}
