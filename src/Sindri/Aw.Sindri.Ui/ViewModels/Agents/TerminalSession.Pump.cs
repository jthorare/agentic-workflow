using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal session (continued): the socket is read and frames are parsed on the pool; the caller's context (the UI thread) only applies and draws the newest frame (#5742).</summary>
internal sealed partial class TerminalSession
{
    internal bool PreserveColumns { get; init; }

    private async Task Pump(ITerminalLink link, CancellationToken cancellationToken)
    {
        var inbox = new TerminalInbox(PreserveColumns);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var reading = Task.Run(() => Read(link, inbox, ends.Token), CancellationToken.None);
        try
        {
            while (await Task.Run(() => inbox.Take(cancellationToken), cancellationToken).ConfigureAwait(true) is { } item)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Grid is { } grid)
                {
                    Show(item.Message, grid);
                }
                else
                {
                    await BecomeReady(link, item.Message, cancellationToken).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            await ends.CancelAsync().ConfigureAwait(true);
            await reading.ConfigureAwait(true);   // the reader is done with the link before the caller disposes it
        }
    }

    // Reads until the socket ends and never throws: how it ended goes into the inbox. A ping is answered here, so a pane that is busy drawing doesn't look dead to Serve.
    private static async Task Read(ITerminalLink link, TerminalInbox inbox, CancellationToken cancellationToken)
    {
        Exception? error = null;
        try
        {
            await foreach (var message in link.Read(cancellationToken).ConfigureAwait(false))
            {
                switch (message.Kind)
                {
                    case TerminalServerKind.Ready or TerminalServerKind.Frame:
                        inbox.Put(message);
                        break;
                    case TerminalServerKind.Ping:
                        _ = await link.Send(TerminalSocketMessages.Pong(), cancellationToken).ConfigureAwait(false);
                        break;
                    case TerminalServerKind.Unknown:
                    default:
                        break;
                }
            }
        }
#pragma warning disable CA1031 // why: whatever broke the reader is the pump's to report; it is thrown again there
        catch (Exception e)
        {
            error = e;
        }
#pragma warning restore CA1031

        inbox.End(error);
    }

    private async Task BecomeReady(ITerminalLink link, TerminalServerMessage message, CancellationToken cancellationToken)
    {
        foreach (var queued in view.Ready())
        {
            _ = await link.Send(queued, cancellationToken).ConfigureAwait(true);
        }

        cancellationToken.ThrowIfCancellationRequested();   // the view switched during a queued key's send: this ready is not the shown pane's news
        view.ReadOnlyPreview(message.ReadOnly);
        _ready = true;
        _ = await SendWanted(link, cancellationToken).ConfigureAwait(true);
        _ = await SendAttention(link, cancellationToken).ConfigureAwait(true);
    }

    private void Show(TerminalServerMessage message, TerminalGrid grid)
    {
        (_height, _hist, _alt) = (message.Status.Height ?? message.Rows.Count, message.Status.Hist, message.Status.Alternate);
        SetBack(message.Status.Back);   // the frame's own offset: one drawn for an older scroll may land after a key
        view.FrameReceived(message.Rows, message.Status.Dead);
        draw(Echoed(grid));
    }
}
