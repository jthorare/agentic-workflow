using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Infrastructure.Files;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>
/// One transcript file that is still being written. Each <see cref="Follow"/> reads the whole lines added since the last one. It starts at most
/// <see cref="Tail"/> bytes before the end, and starts over there once it holds <see cref="MostHeld"/> bytes, so memory stays bounded.
/// </summary>
/// <param name="file">The file.</param>
/// <param name="reader">Makes the provider's line reader.</param>
/// <param name="windows">The most windows to search for a message before what is held, when that has none.</param>
internal sealed class FollowedFile(TranscriptFile file, TranscriptFileReader reader, int windows = 16) : IFollowed
{
    private const int Tail = 4 * 1024 * 1024;
    private const int MostHeld = 16 * 1024 * 1024;

    private MessageLines _lines = new(reader.LineReader(file));
    private long _first;
    private long _next;
    private bool _begun;

    // where the first whole line starts that is held; null until its end is read
    private long? _whole;

    // the messages before what is held, and the place they were searched from; only when what is held had none
    private IReadOnlyList<SessionMessage> _older = [];
    private long? _searched;

    // no message from here on is unknown
    private long _from;

    /// <summary>Reads what was added.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>False when the file can't be read.</returns>
    public async ValueTask<bool> Follow(CancellationToken cancellationToken)
    {
        try
        {
            var stream = Open();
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
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when the file can't be read.</returns>
    public async ValueTask<SessionMessages?> Page(long? after, int most, CancellationToken cancellationToken)
    {
        var held = _lines.Messages();
        if (held.Count == 0 && _first > 0 && !await FindOlder(most, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        List<SessionMessage> all = [.. _older, .. held];
        if (after is not { } position || position < _from)
        {
            return Newest(all, most);
        }

        var newer = all.Where(m => m.Seq > position).ToList();
        return new SessionMessages([.. newer.Take(most)], Earlier: false, More: newer.Count > most);
    }

    /// <summary>The newest messages before a place; call <see cref="Follow"/> first, which also sees a file that was replaced.</summary>
    /// <param name="before">The place.</param>
    /// <param name="most">The most messages to give.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when no whole line starts there or the file can't be read.</returns>
    public async ValueTask<SessionMessages?> PageBefore(long before, int most, CancellationToken cancellationToken)
    {
        // why: the place comes from outside, so only one inside the whole lines of this file is read
        if (before < 0 || before >= _next)
        {
            return null;
        }

        try
        {
            var stream = Open();
            await using (stream.ConfigureAwait(false))
            {
                return await EarlierMessages.Read(new(stream, before, most, () => reader.LineReader(file)), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private SessionMessages Newest(List<SessionMessage> all, int most) =>
        new([.. all.TakeLast(most)], Earlier: _from > 0 || all.Count > most, More: false) { Before = all.Count == 0 && _from > 0 ? _from : null };

    // why: a huge tool result can fill all that is held, and the chat would look empty (issue 6936). Asked every second, so what was found is kept
    private async ValueTask<bool> FindOlder(int most, CancellationToken cancellationToken)
    {
        var start = _whole ?? _first;
        if (_searched == start)
        {
            return true;
        }

        try
        {
            var stream = Open();
            await using (stream.ConfigureAwait(false))
            {
                var place = _whole ?? await EarlierMessages.LineStart(stream, _first, EarlierMessages.DefaultBlock, cancellationToken).ConfigureAwait(false);
                var found = await EarlierMessages.Search(new(stream, place, most, () => reader.LineReader(file)), windows, cancellationToken).ConfigureAwait(false);
                if (found is null)
                {
                    return false;
                }

                (_older, _searched, _from) = (found.Messages, start, found.Before ?? 0);
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private FileStream Open() => new(file.Path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.Asynchronous });

    private void StartOver(long at)
    {
        (_lines, _first, _next, _begun) = (new MessageLines(reader.LineReader(file)), at, at, true);
        (_whole, _older, _searched, _from) = (null, [], null, at);
    }

    private void Take(ReadOnlySpan<byte> added)
    {
        // why: a start in the middle of the file is inside a line, which is dropped
        var inside = _first > 0 && _next == _first;
        int end;
        while ((end = added.IndexOf((byte)'\n')) >= 0)
        {
            if (!inside)
            {
                _lines.Add(added[..end], _next);
            }

            inside = false;
            _next += end + 1;
            added = added[(end + 1)..];
            _whole ??= _next;
        }
    }
}
