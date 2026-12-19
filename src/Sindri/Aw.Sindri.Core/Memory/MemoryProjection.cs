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
    /// <returns>The new file text. Text outside the markers is kept byte for byte.</returns>
    public static string Apply(string file, string block)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(block);
        var start = file.IndexOf(Start, StringComparison.Ordinal);
        var end = start < 0 ? -1 : file.IndexOf(End, start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
        {
            var gap = file.Length == 0 || file.EndsWith('\n') ? string.Empty : "\n";
            return file + gap + block;
        }

        var after = end + End.Length;
        if (after < file.Length && file[after] == '\n')
        {
            after++;
        }

        return string.Concat(file.AsSpan(0, start), block, file.AsSpan(after));
    }

    private static string OneLine(string text) => text
        .Replace("<!--", "&lt;!--", StringComparison.Ordinal)
        .Replace("-->", "--&gt;", StringComparison.Ordinal)
        .ReplaceLineEndings(" ")
        .Trim();
}
