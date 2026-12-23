using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// One live view of a session's terminal. By itself it sends only the answer to a ping; a size, a key or a paste go out when a person asks, over the link
/// that drew the picture they are looking at. What the terminal says is only drawn.
/// </summary>
internal static class LiveStream
{
    /// <summary>Streams until the socket ends. A break after a picture is dialled once more, so that a refusal then says why it broke.</summary>
    /// <param name="connector">Opens the socket.</param>
    /// <param name="open">Which session.</param>
    /// <param name="frame">Told each picture.</param>
    /// <param name="live">Told the link that drew the picture, or null when the computer takes no typing.</param>
    /// <param name="stale">Told that the picture on screen is no longer live.</param>
    /// <param name="cancellationToken">Closes the view.</param>
    /// <returns>Why it ended.</returns>
    internal static async Task<LiveEnd> Run(ITerminalConnector connector, TerminalOpen open, Action<TerminalGrid> frame, Action<ITerminalLink?> live, Action stale, CancellationToken cancellationToken)
    {
        while (true)
        {
            var (end, drawn) = await Once(connector, open, frame, live, cancellationToken).ConfigureAwait(true);
            stale();
            if (end != LiveEnd.Dropped || !drawn)
            {
                return end;
            }
        }
    }

    private static async Task<(LiveEnd End, bool Drawn)> Once(ITerminalConnector connector, TerminalOpen open, Action<TerminalGrid> frame, Action<ITerminalLink?> live, CancellationToken cancellationToken)
    {
        var (drawn, readOnly) = (false, false);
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
                    if (message.Kind == TerminalServerKind.Ready)
                    {
                        readOnly = message.ReadOnly;
                    }
                    else if (message.Kind == TerminalServerKind.Frame)
                    {
                        drawn = true;
                        frame(TerminalFrameParser.Parse(message.Rows, message.Status));
                        live(readOnly ? null : link);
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
