using System.Text;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Turns;
using Aw.Transcripts.Infrastructure.Files;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>
/// One transcript file that is still being written. Each <see cref="Follow"/> reads the whole lines added since the last one. It starts at most
/// <see cref="Tail"/> bytes before the end, and starts over there once it holds <see cref="MostHeld"/> bytes, so memory stays bounded.
/// </summary>
/// <param name="file">The file.</param>
/// <param name="reader">Makes the provider's line reader.</param>
internal sealed class FollowedFile(TranscriptFile file, TranscriptFileReader reader)
{
    private const int Tail = 4 * 1024 * 1024;
    private const int MostHeld = 16 * 1024 * 1024;

    private ParsedFile _parsed = new();
    private ILineReader _lines = reader.LineReader(file);

    // The start of the line each entry first came from. why: Codex replaces an entry when its second record comes, and the message keeps its position
    private List<long> _starts = [];
    private long _first;
    private long _next;
    private bool _begun;

    /// <summary>Reads what was added.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>False when the file can't be read.</returns>
    public async ValueTask<bool> Follow(CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(file.Path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.Asynchronous });
            await using (stream.ConfigureAwait(false))
            {
                var length = stream.Length;
                if (!_begun || length < _next || length - _first > MostHeld)
                {
                    StartOver(Math.Max(0, length - Tail));
                }

                if (length > _next)
                {
                    var added = new byte[length - _next];
                    _ = stream.Seek(_next, SeekOrigin.Begin);
                    var read = await stream.ReadAtLeastAsync(added, added.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    Take(added.AsSpan(0, read));
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The messages after a position, or the newest ones.</summary>
    /// <param name="after">The position; null, or one from before what is held, gives the newest messages.</param>
    /// <param name="most">The most messages to give.</param>
    /// <returns>The messages.</returns>
    public SessionMessages Page(long? after, int most)
    {
        var all = _parsed.Entries.Zip(_starts)
            .Where(static e => e.First is { Kind: EntryKind.Human or EntryKind.Assistant, Text.Length: > 0 })
            .Select(static e => new SessionMessage(e.Second, e.First.Kind == EntryKind.Human, e.First.At, e.First.Text))
            .ToList();
        if (after is not { } position || position < _first)
        {
            return new SessionMessages([.. all.TakeLast(most)], Earlier: _first > 0 || all.Count > most, More: false);
        }

        var newer = all.Where(m => m.Seq > position).ToList();
        return new SessionMessages([.. newer.Take(most)], Earlier: false, More: newer.Count > most);
    }

    private void StartOver(long at) => (_parsed, _lines, _starts, _first, _next, _begun) = (new ParsedFile(), reader.LineReader(file), [], at, at, true);

    private void Take(ReadOnlySpan<byte> added)
    {
        // why: a start in the middle of the file is inside a line, which is dropped
        var inside = _first > 0 && _next == _first;
        int end;
        while ((end = added.IndexOf((byte)'\n')) >= 0)
        {
            if (!inside)
            {
                Line(Encoding.UTF8.GetString(added[..end]));
            }

            inside = false;
            _next += end + 1;
            added = added[(end + 1)..];
        }
    }

    private void Line(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        // the number is only a label here: a message is known by where its line starts
        TranscriptFileReader.ReadLine(_lines, _starts.Count + 1, line, _parsed);
        while (_starts.Count < _parsed.Entries.Count)
        {
            _starts.Add(_next);
        }
    }
}
