using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The file map's symbols column (S-9): one cell per file, and the caption the lens toggle and the footer read.</summary>
internal sealed class SymbolsColumnViewModel
{
    private const int NamesShown = 2;

    // What the code index parses itself (its C# and TypeScript parsers), and the endings the TypeScript parser leaves to the code graph. The app only talks to Sindri over HTTP, so it keeps its own copy.
    private static readonly string[] _parsed = [".cs", ".ts", ".tsx", ".js", ".jsx", ".mts", ".cts", ".mjs", ".cjs"];
    private static readonly string[] _leftToGraph = [".d.ts", ".d.mts", ".d.cts", ".min.js"];

    private readonly Dictionary<string, FileSymbolsEntry> _files;
    private readonly string? _graphWhy;   // the graph reason sentence, when the graph is off or did not build
    private readonly bool _reasonIsSentence;   // the empty reason is a graph reason: whole sentences, not a "symbols · ..." fragment (#3862)
    private readonly bool _current;   // the index answers at the map's commit (state ok, no commit mismatch): only then does a parsed file's dash, or the note line, say what the index holds (#4438, #4586, #4707)

    /// <summary>The column over what the file map served.</summary>
    /// <param name="symbols">The served symbols object.</param>
    internal SymbolsColumnViewModel(SymbolsView symbols)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        (Caption, Dimmed) = SymbolsCaption.Of(symbols);
        if (symbols.AsOfMismatch && symbols.Commit is { } commit && symbols.AsOfCommit is not null && !string.Equals(symbols.State, "unavailable", StringComparison.Ordinal))
        {
            // "from abcdef0, not 1234567" does not fit the heading at 1000 wide (#3996): the heading keeps "from abcdef0", the note line says the rest.
            AsOfNote = Caption;
            Caption = Labels.ContextSymbolsFrom(commit);
        }

        // A catching-up index answers "ok" while it is at another commit: the files may be newer than the index (#4586, #4707). Set before the empty reason, which reads it.
        _current = SymbolsCaption.IsCurrent(symbols);
        var graphWhy = GraphWhy(symbols.Reason);
        _graphWhy = graphWhy;
        if (string.Equals(symbols.State, "ok", StringComparison.Ordinal) && symbols.Files is { Count: 0 })
        {
            // An index that answers with no rows: say why, on the note line under the table, where a sentence has room (#3996). Graph off or down = only the files the index parses itself (C#, TypeScript, JavaScript) get names; graph on = the files have no functions, said only by an index at the map's commit (#4707).
            EmptyReason = graphWhy ?? NoneClaim;
            _reasonIsSentence = graphWhy is not null;
        }

        NoRowTip = graphWhy;

        Unavailable = string.Equals(symbols.State, "unavailable", StringComparison.Ordinal);
        _files = (symbols.Files ?? []).ToDictionary(static f => f.Path, StringComparer.Ordinal);
    }

    /// <summary>"from 7c3e1a2", "from abcdef0, not 1234567", "index not built", ...</summary>
    internal string Caption { get; }

    /// <summary>The whole as-of words ("from abcdef0, not 1234567") when the index and the map are at different commits, for the note line; else null (#3996).</summary>
    internal string? AsOfNote { get; }

    /// <summary>Why an index that answers has no names for these files ("none in these files", only when the index is at the map's commit, #4707; or the graph reason), or null when it has some or is at another commit with the graph on (#3996).</summary>
    internal string? EmptyReason { get; }

    /// <summary>The hover text of a dash cell: why the file has no names, when that is known (the code graph is off or did not build), else null (#3996).</summary>
    internal string? NoRowTip { get; }

    /// <summary>Whether every cell is drawn dimmed (stale or as-of mismatch).</summary>
    internal bool Dimmed { get; }

    /// <summary>Whether the index cannot answer: every cell says the caption instead of names.</summary>
    internal bool Unavailable { get; }

    /// <summary>Whether a file needs the code graph for names: true for every path the index's own parsers (C#, TypeScript, JavaScript) do not read. A dash on a parsed file means the index has no functions for the file, read or skipped (#4418, #4586).</summary>
    /// <param name="path">The repo-relative path.</param>
    /// <returns>True when only the code graph could name this file's functions.</returns>
    internal static bool NeedsGraph(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return !EndsWithAny(path, _parsed) || EndsWithAny(path, _leftToGraph);
    }

    /// <summary>The hover text of the dash cell of one file: the graph sentence when the file needs the code graph (#4418); for a parsed file, that the index has no functions or types for it (#4438), only when the index is at the map's commit and the file's own row, if it has one, is ok (#4586); else null.</summary>
    /// <param name="path">The repo-relative path.</param>
    /// <returns>The graph reason, the no-symbols words, or null.</returns>
    internal string? NoRowTipFor(string path)
    {
        if (NeedsGraph(path))
        {
            return NoRowTip;
        }

        return _current && !RowInDoubt(path) ? Labels.ContextSymbolsNoneInFile : null;
    }

    private static bool EndsWithAny(string path, string[] endings) => Array.Exists(endings, e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    // The file has its own row and that row is not ok (stale): the row describes another commit, so its dash proves nothing (#4586).
    private bool RowInDoubt(string path) => _files.TryGetValue(path, out var file) && !string.Equals(file.State, "ok", StringComparison.Ordinal);

    // The one place that says "none in these files": only an index at the map's commit read these files, so only its "no rows" is a fact about them. An index at another commit may predate them (#4707). The .cs hover reads the same value (#4586).
    private string? NoneClaim => _current ? Labels.ContextSymbolsNoneIndexed : null;

    /// <summary>The note line's symbols words: "symbols · none in these files" when the index is at the map's commit, "symbols · from abcdef0, not 1234567" with no claim about the files when it is not (#4707); a graph reason is whole sentences, so it stands alone, after the commits when they differ (#3862). The graph sentence shows only for a dash on a file the index's parsers do not read (#4418).</summary>
    /// <param name="column">The column's heading word.</param>
    /// <param name="entries">The entries shown: with the graph off or down, a mixed folder (some .cs, some .py) needs the sentence for its unparsed dashes, and a folder of only parsed files never does.</param>
    /// <returns>The words, or empty when there is nothing to say.</returns>
    internal string Note(string column, IEnumerable<FileMapEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var graphSentence = GraphSentence(entries as IReadOnlyCollection<FileMapEntry> ?? [.. entries]);
        if (graphSentence is { } sentence)
        {
            return AsOfNote is null ? sentence : Labels.Dots(column, AsOfNote) + ". " + sentence;
        }

        var none = _reasonIsSentence ? NoneClaim : EmptyReason;
        return AsOfNote is null && none is null ? string.Empty : Labels.Dots(column, AsOfNote, none);
    }

    // The graph sentence for these entries, or null when nothing shown needs the graph (#4418).
    private string? GraphSentence(IReadOnlyCollection<FileMapEntry> list)
    {
        if (!_reasonIsSentence)
        {
            return AnyDash(list) ? _graphWhy : null;
        }

        // Whole-folder empty: the sentence stands unless the folder holds files and every one is parsed by the index. No file entries to judge by (folders only): keep it.
        var files = list.Where(static e => !string.Equals(e.Type, "dir", StringComparison.Ordinal)).ToList();
        return files.Count == 0 || files.Exists(static e => NeedsGraph(e.Path)) ? EmptyReason : null;
    }

    /// <summary>Whether any of these entries is a file whose cell is a dash and that needs the code graph (a parsed file's dash is not one).</summary>
    /// <param name="entries">The entries shown.</param>
    /// <returns>True when a file row would show a dash the graph sentence explains.</returns>
    internal bool AnyDash(IEnumerable<FileMapEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return !Unavailable && entries.Any(e => !string.Equals(e.Type, "dir", StringComparison.Ordinal) && NeedsGraph(e.Path) && string.Equals(Cell(e.Path), Labels.ContextSymbolsNoRow, StringComparison.Ordinal));
    }

    /// <summary>The cell of one file.</summary>
    /// <param name="path">The repo-relative path.</param>
    /// <returns>"setOrientation · resize · +3"; the caption when the index cannot answer; a dash for a file the index does not know.</returns>
    internal string Cell(string path)
    {
        if (Unavailable)
        {
            return Caption;
        }

        if (!_files.TryGetValue(path, out var file) || file.Symbols.Count == 0)
        {
            return Labels.ContextSymbolsNoRow;
        }

        return Labels.ContextSymbolsCell([.. file.Symbols.Take(NamesShown).Select(static s => s.Name)], Math.Max(0, file.Symbols.Count - NamesShown));
    }

    // Why only parsed files get names, with the fix for each reason (#3862): the profile turned the graph off, or the graph did not build; null when the graph is on and up.
    private static string? GraphWhy(string? reason) => reason switch
    {
        "graph-off" => Labels.ContextSymbolsGraphOff,
        "graph-unavailable" => Labels.ContextSymbolsGraphUnavailable,
        _ => null,
    };
}
