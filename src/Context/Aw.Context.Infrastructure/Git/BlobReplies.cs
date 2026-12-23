using System.Globalization;
using System.Text;

namespace Aw.Context.Infrastructure.Git;

/// <summary>
/// Reads the replies of 'git cat-file --batch' one at a time from its stdout, so a batch never has to fit in memory: at most one 64 KB buffer and the
/// wanted start of one file are held, whatever the files' sizes. A reply is '&lt;sha&gt; &lt;type&gt; &lt;size&gt;\n&lt;bytes&gt;\n', or '&lt;id&gt; missing\n'.
/// </summary>
/// <param name="stdout">What git writes.</param>
/// <param name="maxChars">The most characters of a file to keep; the rest is read past.</param>
internal sealed class BlobReplies(Stream stdout, int maxChars)
{
    private readonly byte[] _buffer = new byte[64 * 1024];
    private readonly char[] _chars = new char[Encoding.UTF8.GetMaxCharCount(64 * 1024)];
    private int _at;
    private int _end;

    /// <summary>The next reply.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The start of the blob's text (UTF-8, without a byte order mark), or null when git has no such blob.</returns>
    /// <exception cref="InvalidDataException">Git's output ended early or isn't a reply.</exception>
    internal async ValueTask<string?> Next(CancellationToken cancellationToken)
    {
        var header = (await Line(cancellationToken).ConfigureAwait(false)).Split(' ');
        if (header.Length != 3)
        {
            return null;   // missing or ambiguous
        }

        if (!long.TryParse(header[2], NumberStyles.None, CultureInfo.InvariantCulture, out var size))
        {
            throw new InvalidDataException("git cat-file --batch answered no size");
        }

        var text = await Text(size, cancellationToken).ConfigureAwait(false);
        await Fill(cancellationToken).ConfigureAwait(false);
        _at++;   // the newline after the bytes
        return header[1] == "blob" ? text : null;
    }

    private async ValueTask<string> Line(CancellationToken cancellationToken)
    {
        var line = new StringBuilder();
        while (true)
        {
            await Fill(cancellationToken).ConfigureAwait(false);
            var newline = Array.IndexOf(_buffer, (byte)'\n', _at, _end - _at);
            var stop = newline < 0 ? _end : newline;
            _ = line.Append(Encoding.UTF8.GetString(_buffer, _at, stop - _at));
            _at = stop;
            if (newline >= 0)
            {
                _at++;
                return line.ToString();
            }
        }
    }

    private async ValueTask<string> Text(long size, CancellationToken cancellationToken)
    {
        var decoder = Encoding.UTF8.GetDecoder();
        var text = new StringBuilder();
        for (var left = size; left > 0;)
        {
            await Fill(cancellationToken).ConfigureAwait(false);
            var count = (int)Math.Min(left, _end - _at);
            left -= count;
            if (text.Length <= maxChars)   // one more than wanted, for the byte order mark that goes
            {
                _ = text.Append(_chars, 0, decoder.GetChars(_buffer, _at, count, _chars, 0, flush: left == 0));
            }

            _at += count;
        }

        var start = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;   // what the StreamReader behind a single read drops
        return text.ToString(start, Math.Min(maxChars, text.Length - start));
    }

    // Leaves at least one unread byte in the buffer.
    private async ValueTask Fill(CancellationToken cancellationToken)
    {
        if (_at < _end)
        {
            return;
        }

        _at = 0;
        _end = await stdout.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
        if (_end == 0)
        {
            throw new InvalidDataException("git cat-file --batch ended early");
        }
    }
}
