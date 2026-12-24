using System.Text;

namespace Aw.Sindri.Core.Memory;

/// <summary>
/// The block of owner-written facts that Memory Sync writes into a harness instruction file, between two marker comments.
/// A fact the owner did not write never enters the block, and a fact's text cannot close or reopen the markers.
/// </summary>
public static class MemoryProjection
{
    /// <summary>The line that opens the block.</summary>
    public const string Start = "<!-- sindri:memory:start -->";

    /// <summary>The line that closes the block.</summary>
    public const string End = "<!-- sindri:memory:end -->";

    /// <summary>Renders the block for a set of facts.</summary>
    /// <param name="facts">The unexpired facts to consider.</param>
    /// <returns>The block, ending in a newline: the markers around one bullet per owner-authored fact, oldest first.</returns>
    public static string Render(IEnumerable<MemoryFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var block = new StringBuilder().Append(Start).Append('\n');
        foreach (var fact in facts.Where(static f => f.Provenance.TrustLevel == MemoryTrustLevel.OwnerAuthored).OrderBy(static f => f.CreatedAt).ThenBy(static f => f.Key, StringComparer.Ordinal))
        {
            _ = block.Append("- ").Append(OneLine(fact.Text)).Append('\n');
        }

        return block.Append(End).Append('\n').ToString();
    }

    /// <summary>Puts a block into a file's text: replaces the block that is there, or appends one.</summary>
    /// <param name="file">The file's current text, or empty.</param>
    /// <param name="block">The text <see cref="Render"/> returned.</param>
    /// <returns>The new file text. Text outside the markers is kept byte for byte. Markers count only as whole lines; a start line with no end line after it is dropped, never paired with the new block's end.</returns>
    public static string Apply(string file, string block)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(block);
        var start = LineOf(file, Start, 0);
        var end = start < 0 ? -1 : LineOf(file, End, start + Start.Length);
        if (start >= 0 && end < 0)
        {
            file = string.Concat(file.AsSpan(0, start), file.AsSpan(LineEnd(file, start + Start.Length)));
            start = -1;
        }

        if (start < 0)
        {
            var gap = file.Length == 0 || file.EndsWith('\n') ? string.Empty : "\n";
            return file + gap + block;
        }

        return string.Concat(file.AsSpan(0, start), block, file.AsSpan(LineEnd(file, end + End.Length)));
    }

    // The index of the first line that is exactly the marker at or after from, or -1.
    private static int LineOf(string file, string marker, int from)
    {
        for (var at = file.IndexOf(marker, from, StringComparison.Ordinal); at >= 0; at = file.IndexOf(marker, at + 1, StringComparison.Ordinal))
        {
            var after = at + marker.Length;
            var startsLine = at == 0 || file[at - 1] == '\n';
            var endsLine = after == file.Length || file[after] == '\n' || (file[after] == '\r' && after + 1 < file.Length && file[after + 1] == '\n');
            if (startsLine && endsLine)
            {
                return at;
            }
        }

        return -1;
    }

    // The index just past the line break that ends the line holding position at (the end of the file when there is none).
    private static int LineEnd(string file, int at)
    {
        var newline = file.IndexOf('\n', at);
        return newline < 0 ? file.Length : newline + 1;
    }

    private static string OneLine(string text) => text
        .Replace("<!--", "&lt;!--", StringComparison.Ordinal)
        .Replace("-->", "--&gt;", StringComparison.Ordinal)
        .ReplaceLineEndings(" ")
        .Trim();
}
