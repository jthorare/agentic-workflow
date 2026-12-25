using System.Text;

namespace Aw.Meta.Infrastructure.Processes;

/// <summary>Cuts a stream's chunks into lines and passes on to the tail only those the predicate accepts.</summary>
/// <param name="tail">Where the accepted lines go.</param>
/// <param name="keep">Whether to keep a line (given without its newline).</param>
internal sealed class LineFilter(TailBuffer tail, Func<string, bool> keep)
{
    private readonly StringBuilder _line = new();

    internal void Append(ReadOnlySpan<char> chunk)
    {
        while (chunk.IndexOf('\n') is var end and >= 0)
        {
            _ = _line.Append(chunk[..end]);
            Take();
            chunk = chunk[(end + 1)..];
        }

        _ = _line.Append(chunk);
    }

    /// <summary>Passes on what followed the last newline whatever the predicate says, so the reader sees the output ended inside a line.</summary>
    internal void Finish()
    {
        if (_line.Length > 0)
        {
            tail.Append(_line.ToString());
        }
    }

    private void Take()
    {
        var line = _line.ToString();
        _ = _line.Clear();
        if (keep(line))
        {
            tail.Append(line);
            tail.Append("\n");
        }
    }
}
