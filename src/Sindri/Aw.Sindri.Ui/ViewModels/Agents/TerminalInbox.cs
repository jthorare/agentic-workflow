using System.Threading.Channels;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>
/// Between the socket's reader and the pane (#5742): it holds the `ready` and the newest frame, and nothing else. A frame that arrives before the one ahead of it was
/// taken replaces it, so a pane that draws slower than the agent streams is never more than one frame behind.
/// </summary>
internal sealed class TerminalInbox(bool preserveColumns = false)
{
    private readonly Lock _gate = new();
    private readonly Channel<bool> _news = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true, SingleWriter = true });
    private TerminalServerMessage? _ready;
    private TerminalServerMessage? _frame;

    /// <summary>Puts a `ready` or a frame in; a frame replaces one that still waits.</summary>
    /// <param name="message">The message.</param>
    internal void Put(TerminalServerMessage message)
    {
        lock (_gate)
        {
            if (message.Kind == TerminalServerKind.Ready)
            {
                _ready = message;
            }
            else
            {
                _frame = message;
            }
        }

        _ = _news.Writer.TryWrite(item: true);   // full means the taker has not seen the last news yet: it finds this message too
    }

    /// <summary>The socket ended: what waits is still taken, then <see cref="Take"/> answers null or throws the error.</summary>
    /// <param name="error">Why the reader broke; null for a close.</param>
    internal void End(Exception? error) => _ = _news.Writer.TryComplete(error);

    /// <summary>Waits for the next message: the `ready` first, then the newest frame, parsed. It parses on the caller's thread, so call it off the UI thread.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The message, with its grid for a frame; null once the socket has ended.</returns>
    internal async Task<TerminalInboxItem?> Take(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (Pull() is { } message)
            {
                var grid = message.Kind == TerminalServerKind.Frame
                    ? TerminalFrameParser.Parse(message.Rows, message.Status, preserveColumns)
                    : null;
                return new TerminalInboxItem(message, grid);
            }

            if (!await _news.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            _ = _news.Reader.TryRead(out _);
        }
    }

    private TerminalServerMessage? Pull()
    {
        lock (_gate)
        {
            var next = _ready ?? _frame;
            if (_ready is not null)
            {
                _ready = null;
            }
            else
            {
                _frame = null;
            }

            return next;
        }
    }
}
