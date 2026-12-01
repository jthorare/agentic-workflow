using System.Text.RegularExpressions;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract.Imports;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Results;

namespace Aw.Context.Core.Extract;

/// <summary>
/// Finds the Effect services a repo defines and the files that use them (scoping spec 5.1 item 2, issue 2983). A file that defines a service ('Context.Service',
/// 'Context.Tag', 'Context.GenericTag' or an 'Effect.Service' class) provides a thing 'thing:service/&lt;id&gt;'; a file that yields or pipes a tag it imports uses it,
/// the tag followed through barrels by the same resolver the import edges use. A call shape, not a type fact: regexes over the text with comments removed (and
/// string contents blanked for the uses). Pure and ordered.
/// </summary>
public static partial class EffectServicePass
{
    private static readonly string[] _extensions = [".ts", ".tsx", ".mts", ".js", ".jsx", ".mjs"];

    private sealed record Definition(string File, string Name, string Id);

    /// <summary>Runs the pass over the files.</summary>
    /// <param name="repo">The repo (its name joins the evidence keys).</param>
    /// <param name="files">The files at the commit.</param>
    /// <returns>The service things, the code files that provide or use them and the edges, ordered.</returns>
    public static ExtractedMap Run(ContextRepoName repo, IReadOnlyList<RepoFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var sources = files.Where(f => Recognizers.Source(f) && _extensions.Any(e => f.Path.EndsWith(e, StringComparison.Ordinal))).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        var defined = sources.SelectMany(f => Define(Comments.Strip(f.Text)).Select(d => d with { File = f.Path })).ToList();
        if (defined.Count == 0)
        {
            return ExtractedMap.Empty;
        }

        var byName = defined.GroupBy(d => (d.File, d.Name)).ToDictionary(g => g.Key, g => g.First());
        var resolver = new TsSymbolResolver([.. files.Where(f => !RepoPath.InDependencyFolder(f.Path)).Select(static f => new SourceFile(f.Path, f.Text))]);
        List<GraphEdge> edges = [];
        edges.AddRange(defined.Select(d => Edge(repo, d.File, d, EdgeType.Provides)).OfType<GraphEdge>());
        foreach (var file in sources)
        {
            edges.AddRange(UsedBy(file, resolver, byName).Select(d => Edge(repo, file.Path, d, EdgeType.Uses)).OfType<GraphEdge>());
        }

        var things = defined.Select(d => (Definition: d, Key: ServiceKey(d.Id))).Where(t => t.Key is not null).GroupBy(t => t.Key!.Value.Value, StringComparer.Ordinal)
            .Select(g => new GraphNode(g.First().Key!.Value, g.First().Definition.Id, Provenance.Deterministic, 1.0, [.. g.Select(t => MapExtractor.Evidence(repo, t.Definition.File)).OfType<EvidenceRef>().Distinct()]));
        var code = edges.Select(e => e.From).DistinctBy(k => k.Value, StringComparer.Ordinal).Select(k => MapExtractor.CodeNode(k.Name));
        return ExtractedMap.Empty.Plus(new ExtractedMap([.. things, .. code], edges));
    }

    private static GraphEdge? Edge(ContextRepoName repo, string file, Definition service, EdgeType type) =>
        MapExtractor.CodeKey(file) is { } from && ServiceKey(service.Id) is { } to && MapExtractor.Evidence(repo, file) is { } evidence
            ? new GraphEdge(from, to, type, Provenance.Deterministic, 1.0, [evidence])
            : null;

    private static NodeKey? ServiceKey(string id) => NodeKey.TryFrom("thing:service/" + id, out var key) ? EntryKey.For(key) : null;

    // the services one file defines, from its comment-free text
    private static IEnumerable<Definition> Define(string text) =>
        ConstDefinition.Matches(text).Concat(ClassDefinition.Matches(text))
            .Select(m => new Definition(string.Empty, m.Groups["n"].Value, m.Groups["id"].Value));

    // the services a file uses: the tags its yields and pipes name, found where they are declared
    private static IEnumerable<Definition> UsedBy(RepoFile file, TsSymbolResolver resolver, Dictionary<(string File, string Name), Definition> byName)
    {
        var text = Strings.Replace(Comments.Strip(file.Text), "\"\"");
        return Use.Matches(text).Select(m => Target(file.Path, m.Groups["p"].Value.Split('.'), resolver, byName)).OfType<Definition>()
            .Where(d => !string.Equals(d.File, file.Path, StringComparison.Ordinal)).Distinct();
    }

    private static Definition? Target(string file, string[] path, TsSymbolResolver resolver, Dictionary<(string File, string Name), Definition> byName)
    {
        var symbol = path.Length switch
        {
            1 => resolver.Resolve(file, path[0]),
            2 => resolver.Member(file, path[0], path[1]),
            _ => resolver.Member(file, path[0], path[1]) is { } module && string.Equals(module.Name, TsSymbolResolver.WholeModule, StringComparison.Ordinal) ? new ResolvedSymbol(module.File, path[2]) : null,
        };
        return symbol is not null && byName.TryGetValue((symbol.File, symbol.Name), out var found) ? found : null;
    }

    // 'export const X = Context.Service<X>("id")', '... = Context.Tag("id")<X, S>()' is the class form below, 'Context.GenericTag<X>("id")'
    [GeneratedRegex("(?:^|[\\s;{}])(?:const|let|var)\\s+(?<n>[A-Za-z_$][\\w$]*)\\s*(?::[^=;]+)?=\\s*(?:Context\\.(?:Service|Tag|GenericTag)|GenericTag)\\s*(?:<[^()]*>)?\\s*\\(\\s*(?<q>[\"'`])(?<id>[^\"'`\\r\\n]+)\\k<q>",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConstDefinition { get; }

    // 'class X extends Context.Tag("id")<X, S>()', 'class X extends Effect.Service<X>()("id", {...})', 'class X extends Context.Service<X>()("id")'
    [GeneratedRegex("class\\s+(?<n>[A-Za-z_$][\\w$]*)\\s+extends\\s+(?:Context\\.Tag\\(\\s*(?<q>[\"'`])(?<id>[^\"'`\\r\\n]+)\\k<q>\\s*\\)|(?:Effect|Context)\\.Service\\s*<[^()]*>\\s*\\(\\s*\\)\\s*\\(\\s*(?<q>[\"'`])(?<id>[^\"'`\\r\\n]+)\\k<q>)",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ClassDefinition { get; }

    // 'yield* Tag', 'Effect.flatMap(Tag, ...)' (and andThen, map, tap, service, serviceOption), 'pipe(Tag, ...)', 'Tag.pipe(...)'; the tag is a name, 'Ns.Tag' or 'A.B.Tag'
    [GeneratedRegex("yield\\*\\s*(?<p>[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2})"
        + "|\\bEffect\\.(?:flatMap|andThen|map|tap|service|serviceOption)\\(\\s*(?<p>[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2})\\s*[,)]"
        + "|\\bpipe\\(\\s*(?<p>[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2})\\s*,"
        + "|(?<![\\w$.])(?<p>[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2})\\.pipe\\(",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Use { get; }

    // a string literal, whose contents must not read as code
    [GeneratedRegex("\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"|'(?:[^'\\\\\\r\\n]|\\\\.)*'|`[^`]*`", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Strings { get; }
}
