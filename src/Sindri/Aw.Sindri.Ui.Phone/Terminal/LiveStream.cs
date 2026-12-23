using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// One read-only live view of a session's terminal. It never sends a size, a key or a paste: the computer's terminal stays as it is. What the terminal
/// says is only drawn.
/// </summary>
internal static class LiveStream
{
    /// <summary>Streams until the socket ends. A break after a picture is dialled once more, so that a refusal then says why it broke.</summary>
    /// <param name="connector">Opens the socket.</param>
    /// <param name="open">Which session.</param>
    /// <param name="frame">Told each picture.</param>
    /// <param name="stale">Told that the picture on screen is no longer live.</param>
    /// <param name="cancellationToken">Closes the view.</param>
    /// <returns>Why it ended.</returns>
    internal static async Task<LiveEnd> Run(ITerminalConnector connector, TerminalOpen open, Action<TerminalGrid> frame, Action stale, CancellationToken cancellationToken)
    {
        while (true)
        {
            var (end, drawn) = await Once(connector, open, frame, cancellationToken).ConfigureAwait(true);
            stale();
            if (end != LiveEnd.Dropped || !drawn)
            {
                return end;
            }
        }
    }

    private static async Task<(LiveEnd End, bool Drawn)> Once(ITerminalConnector connector, TerminalOpen open, Action<TerminalGrid> frame, CancellationToken cancellationToken)
    {
        var drawn = false;
        var link = await connector.Connect(open, cancellationToken).ConfigureAwait(true);
        if (link is null)
        {
            return (LiveEnd.Dropped, drawn);
        }

        await using (link.ConfigureAwait(true))
        {
            try
            {
                await foreach (var message in link.Read(cancellationToken).ConfigureAwait(true))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (message.Kind == TerminalServerKind.Frame)
                    {
                        drawn = true;
                        frame(TerminalFrameParser.Parse(message.Rows, message.Status));
                    }
                    else if (message.Kind == TerminalServerKind.Ping)
                    {
                        _ = await link.Send(TerminalSocketMessages.Pong(), cancellationToken).ConfigureAwait(true);
                    }
                }
            }
#pragma warning disable CA1031 // why: a socket that dies without a close frame, or a frame that can't be read, ends as a drop
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                return (LiveEnd.Dropped, drawn);
            }

            return (Ended(link.CloseCode), drawn);
        }
    }

    private static LiveEnd Ended(int? code) => code switch
    {
        4015 => LiveEnd.NoTerminal,
        4016 => LiveEnd.Gone,
        4019 => LiveEnd.TooMany,
        4401 => LiveEnd.AccessEnded,
        4503 => LiveEnd.RemoteOff,
        _ => LiveEnd.Dropped,
    };
}
