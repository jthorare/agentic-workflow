using Aw.Context.Core.Graph;

namespace Aw.Context.Core.Lenses;

/// <summary>
/// The file map's filter (#3675): every path of the repo that holds the text, any case, best match first. The best match is a file whose
/// name is the text, then one whose name starts with it, then one whose name holds it, then one whose directory holds it; a tie goes
/// to the shorter path, then to path order. The answer is the matches as file entries (at most the limit) with the repo's own totals.
/// </summary>
internal static class FileMapFilter
{
    /// <summary>The text to find, or null when the query has no filter to apply (null, empty or white space).</summary>
    /// <param name="query">What was asked.</param>
    /// <returns>The trimmed text, or null.</returns>
    internal static string? TextOf(FileMapQuery query) => string.IsNullOrWhiteSpace(query.Filter) ? null : query.Filter.Trim();

    /// <summary>The matches of one filter as a view.</summary>
    /// <param name="basis">The map version and the commit listed.</param>
    /// <param name="query">What was asked; its limit caps the matches, and unmapped-only drops the mapped ones.</param>
    /// <param name="text">The text from <see cref="TextOf"/>.</param>
    /// <param name="tree">The repo's listing.</param>
    /// <param name="graph">The graph a caller may see.</param>
    /// <returns>The view: its Total is every match, its Totals count every file of the repo.</returns>
    internal static FileMapView Build(FileMapBasis basis, FileMapQuery query, string text, RepoTree tree, GraphSnapshot graph)
    {
        var files = tree.Files;
        var links = FileLinks.For(graph);
        var found = new List<(int Index, int Tier)>();
        for (var i = 0; i < files.Count; i++)
        {
            if (Tier(files[i], text) is { } tier && (!query.UnmappedOnly || FileMapRollup.StatusOf(ChildOf(files, i), tree, links) != FileMapStatus.Mapped))
            {
                found.Add((i, tier));
            }
        }

        var limit = Math.Clamp(query.Limit ?? FileMapBuilder.DefaultLimit, 1, FileMapBuilder.MaxLimit);
        var best = found.OrderBy(static f => f.Tier).ThenBy(f => files[f.Index].Length).ThenBy(f => files[f.Index], StringComparer.Ordinal).Take(limit).ToList();
        var entries = best.Select(f => FileMapRollup.Entry(ChildOf(files, f.Index), tree, links)).ToList();
        var suggested = best.SelectMany(f => links.Suggestions(files[f.Index])).ToList();
        return new FileMapView(1, query.Repo, basis.Sha, basis.MapVersion, query.Draft, string.Empty, entries,
            [.. entries.Where(e => e.Status == FileMapStatus.Unmapped).Select(e => new FileMapUnmapped(e.Path, e.Files))], suggested, FileMapBuilder.Totals(files, links), LensSymbols.Unavailable, NextCursor: null, found.Count);
    }

    // 0 the name is the text, 1 it starts with it, 2 it holds it, 3 only the directory holds it; null when the path doesn't hold it.
    private static int? Tier(string path, string text)
    {
        if (!path.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = path.AsSpan(path.LastIndexOf('/') + 1);
        return name.Equals(text, StringComparison.OrdinalIgnoreCase) ? 0
            : name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 1
            : name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ? 2
            : 3;
    }

    private static TreeChild ChildOf(IReadOnlyList<string> files, int index) =>
        new(files[index][(files[index].LastIndexOf('/') + 1)..], files[index], IsDirectory: false, index, index + 1);
}
