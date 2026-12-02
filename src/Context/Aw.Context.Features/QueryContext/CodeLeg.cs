using Aw.Context.Core.Engine;
using Aw.Context.Core.Symbols;

namespace Aw.Context.Features.QueryContext;

/// <summary>
/// The code leg of a text query (#3215): when a question's words anchor on no map node (or on one whose code isn't the code to change), the files of the code index whose symbols start with those words, or whose path holds them,
/// still answer "which files do I touch". Change verbs and small words are dropped first ("add a new ledger event type" searches 'ledger', 'event' and 'type'). A file is ranked by how many of the words it matches, then by path.
/// Bounded: at most <see cref="MaxTerms"/> words, <see cref="HitsPerSpelling"/> symbols per spelling, and the budget it is given; a repo whose index can't answer, or an index with none, adds nothing and is no error of the query.
/// </summary>
internal sealed class CodeLeg(ICodeSymbolSource source, TimeProvider clock)
{
    /// <summary>The most files a query adds to its code section.</summary>
    internal const int MaxFiles = 25;

    private const int MaxTerms = 6;
    private const int MinTermLength = 3;
    private const int HitsPerSpelling = 40;
    private const int MaxRanked = 100;

    // Words that describe the change, or the question, not the code: they would pick files named after the verb ('AddHandler').
    private static readonly HashSet<string> _skipped = new(StringComparer.Ordinal)
    {
        "add", "adds", "added", "change", "changes", "changed", "new", "make", "makes", "fix", "fixes", "update", "updates", "remove", "removes", "create", "creates", "delete", "deletes",
        "how", "the", "for", "with", "that", "when", "what", "where", "does", "into", "from", "this", "warns", "should", "want", "need",
    };

    /// <summary>The words the index is searched with: lower case, at least 3 characters, no change verb, no repeat, the first <see cref="MaxTerms"/>.</summary>
    /// <param name="terms">The question's terms.</param>
    /// <returns>The words to search.</returns>
    internal static List<string> SearchTerms(IReadOnlyList<string> terms) =>
        [.. terms.Select(t => t.ToLowerInvariant()).Where(t => t.Length >= MinTermLength && !_skipped.Contains(t)).Distinct(StringComparer.Ordinal).Take(MaxTerms)];

    /// <summary>Finds the files for a question's terms in each repo's index.</summary>
    /// <param name="terms">The question's terms.</param>
    /// <param name="repos">The repos the caller may read.</param>
    /// <param name="budget">How long the leg may take.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The files, best first; empty when nothing matched or no index answered.</returns>
    internal async ValueTask<IReadOnlyList<CodeLegFile>> Find(IReadOnlyList<string> terms, IReadOnlyList<ContextRepo> repos, TimeSpan budget, CancellationToken cancellationToken)
    {
        var search = SearchTerms(terms);
        if (search.Count == 0 || repos.Count == 0)
        {
            return [];
        }

        using var limit = new CancellationTokenSource(budget, clock);   // the TimeProvider's timer, so a test drives it with a fake clock
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        var found = new Dictionary<string, FileHits>(StringComparer.Ordinal);
        try
        {
            foreach (var repo in repos)
            {
                await Read(repo, search, found, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The budget ran out: the files found so far stand.
        }

        return Ranked(found, search);
    }

    // One repo: each word, in each spelling an index may hold a name in; the first read that fails ends the repo (it has no answer, which is not an error of the query).
    private async ValueTask Read(ContextRepo repo, List<string> search, Dictionary<string, FileHits> found, CancellationToken cancellationToken)
    {
        foreach (var term in search)
        {
            foreach (var spelling in Spellings(term))
            {
                var answer = await source.FindSymbols(repo.Name, new SymbolQuery(spelling, Prefix: true, Max: HitsPerSpelling), asOf: null, cancellationToken).ConfigureAwait(false);
                if (answer.IsError)
                {
                    return;
                }

                foreach (var site in answer.Value.Rows.Select(h => h.Site).Where(s => !repo.Denies(s.Path)))
                {
                    if (!found.TryGetValue(site.Path, out var hits))
                    {
                        found[site.Path] = hits = new FileHits(site.Path);
                    }

                    _ = hits.Symbols.TryAdd(term, site.Name);   // first spelling wins; a later hit on the same term is not an error
                }
            }
        }
    }

    // The word as written, capitalized (a type), and without a plural 's'.
    private static IEnumerable<string> Spellings(string term)
    {
        var stem = term.Length > MinTermLength && term.EndsWith('s') ? term[..^1] : term;
        return new[] { term, Capitalized(term), stem, Capitalized(stem) }.Distinct(StringComparer.Ordinal);
    }

    private static string Capitalized(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    private static List<CodeLegFile> Ranked(Dictionary<string, FileHits> found, List<string> search) =>
        [.. found.Values.Select(f => (File: f, Matched: search.Where(t => f.Symbols.ContainsKey(t) || f.Path.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList()))
            .OrderByDescending(f => f.Matched.Count).ThenByDescending(f => f.File.Symbols.Count).ThenBy(f => f.File.Path, StringComparer.Ordinal)
            .Take(MaxRanked).Select(f => new CodeLegFile(f.File.Path, Why(f.File, f.Matched)))];

    private static string Why(FileHits file, List<string> matched)
    {
        List<string> reasons = [];
        if (matched.FirstOrDefault(file.Symbols.ContainsKey) is { } symbolTerm)
        {
            reasons.Add($"symbol {file.Symbols[symbolTerm]} matches '{symbolTerm}'");
        }

        if (matched.FirstOrDefault(t => file.Path.Contains(t, StringComparison.OrdinalIgnoreCase)) is { } pathTerm)
        {
            reasons.Add($"path matches '{pathTerm}'");
        }

        return string.Join("; ", reasons);
    }

    /// <summary>What one file's symbols matched: the first symbol name per search word.</summary>
    private sealed class FileHits(string path)
    {
        internal string Path { get; } = path;

        internal Dictionary<string, string> Symbols { get; } = new(StringComparer.Ordinal);
    }
}
