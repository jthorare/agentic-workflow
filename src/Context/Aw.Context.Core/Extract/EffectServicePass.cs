using System.Text.RegularExpressions;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract.Imports;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Results;

namespace Aw.Context.Core.Extract;

/// <summary>
/// Finds the Effect services a repo defines, the files that use them, the files that build a layer of one and the files that wire layers together (scoping spec 5.1 item 2, issue 2983). A file that defines a service ('Context.Service',
/// 'Context.Tag', 'Context.GenericTag' or an 'Effect.Service' class) provides a thing 'thing:service/&lt;id&gt;'; a file that yields or pipes a tag it imports uses it,
/// the tag followed through barrels by the same resolver the import edges use. A call shape, not a type fact: regexes over the text with comments removed (and
/// string contents blanked for the uses). A file that builds 'Layer.effect(Tag, ...)' or 'Context.make(Tag, ...)' provides the tag's service too; 'Layer.provide(Inner)' and 'mergeAll' make a layer-wires edge to the file that declares each inner layer. Pure and ordered.
/// </summary>
public static partial class EffectServicePass
{
    private static readonly string[] _extensions = [".ts", ".tsx", ".mts", ".js", ".jsx", ".mjs"];

    private sealed record Definition(string File, string Name, string Id);

    private sealed record Source(string Path, string Stripped, string Code)
    {
        // the text without comments, and again with string contents blanked
        public static Source Of(RepoFile file)
        {
            var stripped = Comments.Strip(file.Text);
            return new Source(file.Path, stripped, Strings.Replace(stripped, "\"\""));
        }
    }

    /// <summary>Runs the pass over the files.</summary>
    /// <param name="repo">The repo (its name joins the evidence keys).</param>
    /// <param name="files">The files at the commit.</param>
    /// <returns>The service things, the code files that provide or use them, the layer wires between code files and the edges, ordered.</returns>
    public static ExtractedMap Run(ContextRepoName repo, IReadOnlyList<RepoFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var sources = files.Where(f => Recognizers.Source(f) && _extensions.Any(e => f.Path.EndsWith(e, StringComparison.Ordinal))).OrderBy(f => f.Path, StringComparer.Ordinal)
            .Select(static f => Source.Of(f)).ToList();
        var defined = sources.SelectMany(f => Define(f.Stripped).Select(d => d with { File = f.Path })).ToList();
        var layers = sources.SelectMany(f => LayerDefinition.Matches(f.Code).Select(m => (f.Path, m.Groups["n"].Value))).ToHashSet();
        if (defined.Count == 0 && layers.Count == 0)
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
            edges.AddRange(BuiltBy(file, resolver, byName).Select(d => Edge(repo, file.Path, d, EdgeType.Provides)).OfType<GraphEdge>());
            edges.AddRange(WiredBy(file, resolver, layers).Select(to => WireEdge(repo, file.Path, to)).OfType<GraphEdge>());
        }

        edges = [.. edges.DistinctBy(e => (e.From.Value, e.To.Value, e.Type))];
        var things = defined.Select(d => (Definition: d, Key: ServiceKey(d.Id))).Where(t => t.Key.HasValue).Select(t => (t.Definition, Key: t.Key.GetValueOrDefault()))
            .GroupBy(t => t.Key.Value, StringComparer.Ordinal)
            .Select(g => new GraphNode(g.First().Key, g.First().Definition.Id, Provenance.Deterministic, 1.0, [.. g.Select(t => MapExtractor.Evidence(repo, t.Definition.File)).OfType<EvidenceRef>().Distinct()]));
        var code = edges.SelectMany(static e => e.Type == EdgeType.LayerWires ? (IEnumerable<NodeKey>)[e.From, e.To] : [e.From]).DistinctBy(k => k.Value, StringComparer.Ordinal).Select(k => MapExtractor.CodeNode(k.Name));
        return ExtractedMap.Empty.Plus(new ExtractedMap([.. things, .. code], edges));
    }

    private static GraphEdge? Edge(ContextRepoName repo, string file, Definition service, EdgeType type) =>
        MapExtractor.CodeKey(file) is { } from && ServiceKey(service.Id) is { } to && MapExtractor.Evidence(repo, file) is { } evidence
            ? new GraphEdge(from, to, type, Provenance.Deterministic, 1.0, [evidence])
            : null;

    private static GraphEdge? WireEdge(ContextRepoName repo, string file, string layerFile) =>
        MapExtractor.CodeKey(file) is { } from && MapExtractor.CodeKey(layerFile) is { } to && MapExtractor.Evidence(repo, file) is { } evidence
            ? new GraphEdge(from, to, EdgeType.LayerWires, Provenance.Deterministic, 1.0, [evidence])
            : null;

    private static NodeKey? ServiceKey(string id) => NodeKey.TryFrom("thing:service/" + id, out var key) ? EntryKey.For(key) : null;

    // the services one file defines, from its comment-free text
    private static IEnumerable<Definition> Define(string text) =>
        ConstDefinition.Matches(text).Concat(ClassDefinition.Matches(text))
            .Select(m => new Definition(string.Empty, m.Groups["n"].Value, m.Groups["id"].Value));

    // the services a file uses: the tags its yields and pipes name, found where they are declared
    private static IEnumerable<Definition> UsedBy(Source file, TsSymbolResolver resolver, Dictionary<(string File, string Name), Definition> byName) =>
        Use.Matches(file.Code).Select(m => Target(file.Path, m.Groups["p"].Value.Split('.'), resolver, byName)).OfType<Definition>()
            .Where(d => !string.Equals(d.File, file.Path, StringComparison.Ordinal)).Distinct();

    // the services a file builds a layer of ('Layer.effect(Tag, ...)', 'Context.make(Tag, ...)'); the file that defines the tag already provides it
    private static IEnumerable<Definition> BuiltBy(Source file, TsSymbolResolver resolver, Dictionary<(string File, string Name), Definition> byName) =>
        Build.Matches(file.Code).Select(m => Target(file.Path, m.Groups["p"].Value.Split('.'), resolver, byName)).OfType<Definition>()
            .Where(d => !string.Equals(d.File, file.Path, StringComparison.Ordinal)).Distinct();

    // the files whose layers a file wires: each name in 'Layer.provide(...)', 'provideMerge', 'merge' and 'mergeAll', found where it is declared as a layer
    private static IEnumerable<string> WiredBy(Source file, TsSymbolResolver resolver, HashSet<(string Path, string Name)> layers) =>
        WireCall.Matches(file.Code).SelectMany(m => m.Groups["a"].Value.Split(',')).Select(a => a.Trim(' ', '\t', '\r', '\n', '[', ']')).Where(a => NamePath.IsMatch(a))
            .Select(a => Symbol(file.Path, a.Split('.'), resolver)).OfType<ResolvedSymbol>().Where(s => layers.Contains((s.File, s.Name)) && !string.Equals(s.File, file.Path, StringComparison.Ordinal))
            .Select(s => s.File).Distinct(StringComparer.Ordinal);

    private static Definition? Target(string file, string[] path, TsSymbolResolver resolver, Dictionary<(string File, string Name), Definition> byName) =>
        path.Length == 1 && byName.TryGetValue((file, path[0]), out var local) ? local
        : Symbol(file, path, resolver) is { } symbol && byName.TryGetValue((symbol.File, symbol.Name), out var found) ? found : null;

    private static ResolvedSymbol? Symbol(string file, string[] path, TsSymbolResolver resolver) =>
        path.Length switch
        {
            1 => resolver.Resolve(file, path[0]),
            2 => resolver.Member(file, path[0], path[1]),
            _ => resolver.Member(file, path[0], path[1]) is { } module && string.Equals(module.Name, TsSymbolResolver.WholeModule, StringComparison.Ordinal) ? new ResolvedSymbol(module.File, path[2]) : null,
        };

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

    // 'const X = Layer.effect(...)', and any other 'Layer.' call: a name a file declares as a layer
    [GeneratedRegex("(?:^|[\\s;{}])(?:const|let|var)\\s+(?<n>[A-Za-z_$][\\w$]*)\\s*(?::[^=;]+)?=\\s*Layer\\.[A-Za-z]+", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LayerDefinition { get; }

    // 'Layer.effect(Tag, ...)' (and succeed, scoped, sync, the Context forms), 'Context.make(Tag, ...)': the tag is a name, 'Ns.Tag' or 'A.B.Tag'
    [GeneratedRegex("\\bLayer\\.(?:effect|succeed|scoped|sync|effectContext|succeedContext|scopedContext)(?:<[^()]*>)?\\(\\s*(?<p>[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2})\\s*[,)]"
        + "|\\bContext\\.make\\(\\s*(?<p>[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2})\\s*,",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Build { get; }

    // 'Layer.provide(A)', 'Layer.mergeAll(A, B)', 'Layer.provideMerge([A, B])': the arguments with no call inside them
    [GeneratedRegex("\\bLayer\\.(?:provide|provideMerge|merge|mergeAll)\\(\\s*(?<a>[^()]*)\\)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WireCall { get; }

    // one argument that is a name, 'Ns.Name' or 'A.B.Name'
    [GeneratedRegex("^[A-Za-z_$][\\w$]*(?:\\.[A-Za-z_$][\\w$]*){0,2}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamePath { get; }

    // a string literal, whose contents must not read as code
    [GeneratedRegex("\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"|'(?:[^'\\\\\\r\\n]|\\\\.)*'|`[^`]*`", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Strings { get; }
}
