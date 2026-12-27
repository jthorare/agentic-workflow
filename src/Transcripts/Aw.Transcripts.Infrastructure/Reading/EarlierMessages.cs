using Aw.Transcripts.Core.Messages;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>
/// The messages of a transcript before a place (issue 6039), read from the place towards the start of the file in a window that
/// starts at one block and doubles up to the budget. So each byte is read once, and a long conversation is never read whole.
/// </summary>
internal static class EarlierMessages
{
    internal const int DefaultBlock = 64 * 1024;
    private const int DefaultBudget = 4 * 1024 * 1024;

    /// <summary>Reads back from a place, one full window after the other, until one holds a message.</summary>
    /// <param name="ask">The transcript, the place and how much to read.</param>
    /// <param name="windows">The most windows to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages, or none and the place to go on from; null when no line starts at the place.</returns>
    internal static async ValueTask<SessionMessages?> Search(Ask ask, int windows, CancellationToken cancellationToken)
    {
        var read = await Read(ask, cancellationToken).ConfigureAwait(false);
        for (var done = 1; done < windows && read is { Messages.Count: 0, Before: { } place }; done++)
        {
            read = await Read(ask with { Before = place }, cancellationToken).ConfigureAwait(false);
        }

        return read;
    }

    /// <summary>The newest messages that start before a place.</summary>
    /// <param name="ask">The transcript, the place and how much to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when no line starts at the place.</returns>
    internal static async ValueTask<SessionMessages?> Read(Ask ask, CancellationToken cancellationToken)
    {
        var (stream, before, most, lines) = (ask.Stream, ask.Before, ask.Most, ask.Lines);
        var (block, budget) = (ask.Block, ask.Budget);
        if (before == 0)
        {
            return new SessionMessages([], Earlier: false, More: false);
        }

        byte[] window = [];
        while (true)
        {
            var size = (int)Math.Min(before, Math.Min(budget, Math.Max(block, window.Length * 2L)));
            window = await Grow(stream, before, window, size, cancellationToken).ConfigureAwait(false);
            if (window[^1] != '\n')
            {
                return null;
            }

            var from = before - size;
            // why: a window that starts in the middle of the file starts inside a line, which is left for the next one
            var first = from == 0 ? 0 : Array.IndexOf(window, (byte)'\n') + 1;
            var said = Parse(window, first, from, lines());
            if (said.Count > most)
            {
                return Page([.. said.TakeLast(most)]);
            }

            if (from == 0)
            {
                return new SessionMessages(said, Earlier: false, More: false);
            }

            if (size == budget)
            {
                return first < size ? Full(said, window, first, from, block) : await Over(stream, from, block, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static SessionMessages Page(IReadOnlyList<SessionMessage> page) => new(page, Earlier: true, More: false) { Before = page[0].Seq };

    // The window is full and holds too few messages: they are the answer, and the next one goes on before them.
    // why: the first block of the window is only context. Codex writes a prompt twice, and the second copy alone would be a message of its own
    private static SessionMessages Full(List<SessionMessage> said, byte[] window, int first, long from, int block)
    {
        var later = block < window.Length ? Array.IndexOf(window, (byte)'\n', block - 1) + 1 : 0;
        var cut = from + (later > first && later < window.Length ? later : first);
        return new SessionMessages([.. said.Where(m => m.Seq >= cut)], Earlier: true, More: false) { Before = cut };
    }

    // why: one line fills the whole window (a huge tool result): step over it, or the same place would be asked for ever
    private static async ValueTask<SessionMessages> Over(Stream stream, long end, int block, CancellationToken cancellationToken)
    {
        var start = await LineStart(stream, end, block, cancellationToken).ConfigureAwait(false);
        return new SessionMessages([], Earlier: start > 0, More: false) { Before = start > 0 ? start : null };
    }

    /// <summary>Where the line starts that holds the byte before a position, or that starts at the position.</summary>
    /// <param name="stream">The transcript.</param>
    /// <param name="end">The position.</param>
    /// <param name="block">How much to read at a time.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The start of the line.</returns>
    internal static async ValueTask<long> LineStart(Stream stream, long end, int block, CancellationToken cancellationToken)
    {
        var piece = new byte[block];
        while (end > 0)
        {
            var size = (int)Math.Min(end, block);
            end -= size;
            await Fill(stream, end, piece.AsMemory(0, size), cancellationToken).ConfigureAwait(false);
            if (piece.AsSpan(0, size).LastIndexOf((byte)'\n') is var found and >= 0)
            {
                return end + found + 1;
            }
        }

        return 0;
    }

    private static async ValueTask<byte[]> Grow(Stream stream, long before, byte[] window, int size, CancellationToken cancellationToken)
    {
        var grown = new byte[size];
        window.CopyTo(grown, size - window.Length);
        await Fill(stream, before - size, grown.AsMemory(0, size - window.Length), cancellationToken).ConfigureAwait(false);
        return grown;
    }

    private static async ValueTask Fill(Stream stream, long at, Memory<byte> into, CancellationToken cancellationToken)
    {
        _ = stream.Seek(at, SeekOrigin.Begin);
        await stream.ReadExactlyAsync(into, cancellationToken).ConfigureAwait(false);
    }

    private static List<SessionMessage> Parse(byte[] window, int first, long from, ILineReader reader)
    {
        var lines = new MessageLines(reader);
        var rest = window.AsSpan(first);
        var at = from + first;
        int end;
        while ((end = rest.IndexOf((byte)'\n')) >= 0)
        {
            lines.Add(rest[..end], at);
            at += end + 1;
            rest = rest[(end + 1)..];
        }

        return lines.Messages();
    }

    /// <param name="Stream">The transcript.</param>
    /// <param name="Before">The place: where a line starts. It is not past the end of the file.</param>
    /// <param name="Most">The most messages to give.</param>
    /// <param name="Lines">Makes the provider's line reader.</param>
    /// <param name="Block">The first window, and what stands before the first message of a full one.</param>
    /// <param name="Budget">The largest window.</param>
    internal sealed record Ask(Stream Stream, long Before, int Most, Func<ILineReader> Lines, int Block = DefaultBlock, int Budget = DefaultBudget);
}
