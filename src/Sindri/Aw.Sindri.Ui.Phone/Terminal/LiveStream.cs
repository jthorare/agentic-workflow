using System.Runtime.CompilerServices;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// One live view of a session's terminal. By itself it sends only the answer to a ping; a size, a place in the older lines, a key or a paste go out when a person asks, over the link
/// that drew the picture they are looking at. What the terminal says is only drawn.
/// </summary>
internal static class LiveStream
{
    /// <summary>The longest a live link may say nothing. The computer pings every 15 seconds.</summary>
    private static readonly TimeSpan _silence = TimeSpan.FromSeconds(20);
    private const string KeepsStopping = "The live view keeps stopping.";

    /// <summary>Streams until the socket ends. A break after a picture is dialled once more, so that a refusal then says why it broke; links that keep breaking
    /// soon after a picture are dialled after a growing pause. A break is dialled again too when
    /// the address changed meanwhile. A computer that didn't answer in time is asked again, after a growing pause and also over a break, until it draws, says why not,
    /// or the view closes.</summary>
    /// <param name="connector">Opens the socket.</param>
    /// <param name="open">Which session, and where to dial. Asked before each dial: a new connection to the computer may forward another port.</param>
    /// <param name="events">What is told as it goes.</param>
    /// <param name="drawnBefore">A picture of this session was drawn before this run.</param>
    /// <param name="cancellationToken">Closes the view.</param>
    /// <returns>Why it ended.</returns>
    internal static async Task<LiveEnd> Run(ITerminalConnector connector, Func<TerminalOpen> open, LiveEvents events, bool drawnBefore, CancellationToken cancellationToken)
    {
        var seen = drawnBefore;   // a picture came once, so this session has a terminal
        var unanswered = 0;   // in a row, since the last picture
        var breaks = 0;   // links in a row that drew and then broke soon
        while (true)
        {
            var since = events.Clock.GetTimestamp();
            var dialled = open();
            var (end, drawn) = await Once(connector, dialled, events, cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();   // a view that closed says nothing more
            events.Stale();
            unanswered = drawn ? 0 : unanswered;
            seen |= drawn;

            // why: a break while the computer is being asked says nothing about the session. Nor does a dial that finds nothing after a picture:
            // a Sindri that restarts answers nothing for some seconds, while the link stays up. One that moved is dialled at once
            if (Unanswered(end, unanswered, seen && !drawn && SameForward(open().Api, dialled.Api)))
            {
                await Pause(events, LiveEnd.NoAnswer.Words(), ++unanswered, cancellationToken).ConfigureAwait(true);
            }
            else if (end != LiveEnd.Dropped || (!drawn && open().Api == dialled.Api))
            {
                return end;
            }
            else if (drawn)
            {
                breaks = await Broke(events, since, breaks, cancellationToken).ConfigureAwait(true);
            }
        }
    }

    // why: a link that is gone gives port 0. Nothing is asked again there, so the stream ends
    private static bool SameForward(Uri now, Uri dialled) => now == dialled && now.Port != 0;

    private static bool Unanswered(LiveEnd end, int unanswered, bool lostAfterAPicture) =>
        end == LiveEnd.NoAnswer || (end == LiveEnd.Dropped && (unanswered > 0 || lostAfterAPicture));

    // why: a computer that draws and breaks every time would be dialled without rest, which empties the battery. A link that held for a while starts over
    private static async Task<int> Broke(LiveEvents events, long since, int breaks, CancellationToken cancellationToken)
    {
        breaks = events.Clock.GetElapsedTime(since) < _silence ? breaks + 1 : 1;
        if (breaks > 1)
        {
            await Pause(events, KeepsStopping, breaks - 1, cancellationToken).ConfigureAwait(true);
        }

        return breaks;
    }

    private static Task Pause(LiveEvents events, string words, int attempt, CancellationToken cancellationToken)
    {
        events.Waiting(words);
        return Task.Delay(LinkRules.Backoff(attempt), events.Clock, cancellationToken);
    }

    private static async Task<(LiveEnd End, bool Drawn)> Once(ITerminalConnector connector, TerminalOpen open, LiveEvents events, CancellationToken cancellationToken)
    {
        var (drawn, readOnly, resizable) = (false, false, true);
        var link = await connector.Connect(open, cancellationToken).ConfigureAwait(true);
        if (link is null)
        {
            return (LiveEnd.Dropped, drawn);
        }

        await using (link.ConfigureAwait(true))
        {
            try
            {
                await foreach (var (message, picture) in Hear(link, events.Clock, cancellationToken).ConfigureAwait(true))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (message.Kind == TerminalServerKind.Ready)
                    {
                        (readOnly, resizable) = (message.ReadOnly, message.Resizable != false);   // an older Sindri does not say
                    }
                    else if (picture is not null)
                    {
                        drawn = true;
                        events.Frame(picture, message.Status.Hist);
                        events.Live(readOnly ? null : link, resizable);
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

    // why: a network that hangs leaves the socket open, the picture looking live and the keys piling up
    private static async IAsyncEnumerable<Heard> Hear(ITerminalLink link, TimeProvider clock, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var silent = new CancellationTokenSource(Timeout.InfiniteTimeSpan, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, silent.Token);
        silent.CancelAfter(_silence);
        var messages = link.Read(either.Token).GetAsyncEnumerator(either.Token);
        await using (messages.ConfigureAwait(true))
        {
            while (await Heard.Next(messages).ConfigureAwait(true) is { } heard)
            {
                silent.CancelAfter(_silence);
                yield return heard;
            }
        }
    }

    private static LiveEnd Ended(int? code) => code switch
    {
        4015 => LiveEnd.NoTerminal,
        4016 => LiveEnd.Gone,
        4017 => LiveEnd.NoAnswer,
        4019 => LiveEnd.TooMany,
        4401 => LiveEnd.AccessEnded,
        4503 => LiveEnd.RemoteOff,
        _ => LiveEnd.Dropped,
    };
}
