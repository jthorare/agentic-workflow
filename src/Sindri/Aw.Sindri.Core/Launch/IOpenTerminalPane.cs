using Aw.Kernel;

namespace Aw.Sindri.Core.Launch;

/// <summary>One open pane. Disposing it detaches and never stops the session.</summary>
public interface IOpenTerminalPane : IAsyncDisposable
{
    /// <summary>Where the pane lives.</summary>
    public TerminalHost Host { get; }

    /// <summary>
    /// True when the pane only shows: <see cref="SendKey"/>, <see cref="SendText"/> and <see cref="Paste"/> are refused. A tmux pane is never read-only; a Rex block is when
    /// Sindri could not check that it is a live agent block (boards spec PR 4), and the view then offers Open in Rex.
    /// </summary>
    public bool ReadOnly { get; }

    /// <summary>True when Sindri launched the session that runs in the pane, false for one the owner opened: the 'ready' message's 'startedBySindri' (teams seam 7).</summary>
    public bool StartedBySindri { get; }

    /// <summary>True when <see cref="Resize"/> changes the size of the session's window: the 'ready' message's 'resizable' (teams seam 7). Both answer from this one decision.</summary>
    public bool Resizable { get; }

    /// <summary>
    /// The frames, at most 15 a second (<see cref="TerminalPoll"/>: fewer without focus, none off screen) and none while the screen is unchanged. A key sent through <see cref="SendKey"/> or <see cref="SendText"/>
    /// makes one capture at once instead of waiting for the next tick, and that tick is skipped so the cap holds (perf D14).
    /// </summary>
    /// <param name="cancellationToken">Ends the sequence.</param>
    /// <returns>The frames; the sequence ends after a frame with Dead set, or with SND-AGENT-016 raised when tmux goes away.</returns>
    public IAsyncEnumerable<TerminalFrame> Frames(CancellationToken cancellationToken);

    /// <summary>
    /// Sets how often the pane is captured (<see cref="TerminalPoll"/>); a new stream starts <see cref="PaneAttention.Focused"/>. A change makes one capture at once,
    /// so a pane that comes back on screen shows the current screen without waiting.
    /// </summary>
    /// <param name="attention">Focused, visible or hidden.</param>
    public void Attend(PaneAttention attention);

    /// <summary>Sends one named key ('Enter', 'C-c'); a name outside the list is dropped.</summary>
    /// <param name="key">The key name (<see cref="TerminalKeys"/>).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or an invalid error for a name outside the list.</returns>
    public ValueTask<Result<Unit>> SendKey(string key, CancellationToken cancellationToken);

    /// <summary>Sends literal text (at most 4 KiB).</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or an invalid error when the text is over 4 KiB.</returns>
    public ValueTask<Result<Unit>> SendText(string text, CancellationToken cancellationToken);

    /// <summary>Sends one bracketed paste (at most 256 KiB).</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or an invalid error when the text is over 256 KiB.</returns>
    public ValueTask<Result<Unit>> Paste(string text, CancellationToken cancellationToken);

    /// <summary>Sets how Sindri draws; on a foreign socket it never resizes the window.</summary>
    /// <param name="size">The size, 20 to 400 columns and 5 to 200 rows.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or an invalid error for a size out of range.</returns>
    public ValueTask<Result<Unit>> Resize(HostSize size, CancellationToken cancellationToken);

    /// <summary>
    /// Shows history instead of the live screen (agents spec §15.8, the 'scroll' message). <paramref name="back"/> is the number of rows above the live screen's top:
    /// 0 is live. The source clamps it to 0..<see cref="TerminalFrame.Hist"/> and reads the rows with 'capture-pane -S -E', never copy-mode. While it is above 0 and
    /// the history grows by k rows, the offset grows by k, so the view stays on the same lines. <see cref="SendKey"/>, <see cref="SendText"/> and <see cref="Paste"/>
    /// set it back to 0, and <see cref="Resize"/> keeps it and clamps it again. It makes one capture at once, like a key. On the alternate screen it stays 0.
    /// </summary>
    /// <param name="back">The offset; a negative number is 0.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success: an offset past the history is clamped, not refused.</returns>
    public ValueTask<Result<Unit>> Scroll(int back, CancellationToken cancellationToken);

    /// <summary>
    /// Handles a mouse-wheel or trackpad scroll delta (positive up / back, negative down / towards live) at the 1-based cell (<paramref name="col"/>, <paramref name="row"/>).
    /// On the normal screen with scrollback history, adjusts the scrollback offset by <paramref name="delta"/> rows; on the alternate screen (or a pane with mouse reporting
    /// enabled and no history), forwards mouse wheel escape sequences or Up/Down keys so full-screen TUI agent chats scroll natively.
    /// </summary>
    /// <param name="delta">Relative rows to scroll: positive up / into history, negative down / towards live.</param>
    /// <param name="col">1-based pointer column in the pane, or 0 to use the pane center.</param>
    /// <param name="row">1-based pointer row in the pane, or 0 to use the pane center.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or an error when the pane is gone.</returns>
    public ValueTask<Result<Unit>> Wheel(int delta, int col, int row, CancellationToken cancellationToken);
}
