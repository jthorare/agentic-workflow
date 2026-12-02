using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Lenses;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Map;
using Aw.Context.Core.Models;
using Aw.Context.Core.Ranking;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Ids;

namespace Aw.Context.Features.QueryContext;

/// <summary>
/// The query pipeline (spec §8.2): scope and gate; anchors from the map (the node shape's key, alias or name; the text
/// shape's whole node names) with their graph sections (<see cref="GraphAnswer"/>); terms (the question's, or the node
/// anchor's name); every source searched under the
/// deadline (a missing source is degraded; all of them missing is SND-CONTEXT-011), canonical dedup and RRF, the top
/// items fetched and cleaned once at the ingest boundary, one batched version check per source, then packing,
/// citations and per-field egress scrubbing (<see cref="ResultAssembly"/>). Ingest and egress both use this call's
/// scrubbers, built from the approved profile's extra patterns, and so does the map's text. A text question asked with no
/// map (or by a session whose repo implements none of it) is answered from the sources alone. A live query also searches the record store's lexical leg as one more source (<see cref="RecordStoreSource"/>). No model is called unless 'context.ranker.rerank' is on (Phase 8: <see cref="RankerStage"/>).
/// </summary>
internal sealed partial class QueryPipeline(IScrubberFactory scrubberFactory, IIdGenerator ids, TimeProvider clock, IIntentStore intents, IModelPort model,
    RecordSearch lexical)
{
    private static readonly SourceId _linearLive = SourceId.From("linear");

    private readonly RankerStage _ranker = new(model, clock);


    /// <summary>Answers one question over the given map and catalog.</summary>
    /// <param name="request">The question and its scope.</param>
    /// <param name="inputs">Where the map and the sources come from: the live ones for a query, an as-of view for a backtest arm.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The packed result, or the query's error.</returns>
    public async ValueTask<Result<ContextResult>> Run(QueryContextRequest request, PipelineInputs inputs, CancellationToken cancellationToken)
    {
        var settings = SettingsReader.Read(request.Scope.Settings);
        var scrubbers = settings.Bind(s => scrubberFactory.For(s.ExtraPatterns));
        var repos = scrubbers.Bind(_ => ScopeRules.Resolve(settings.Value, request.Scope.Repos, request.Scope.Caller, request.Scope.LeftOut));
        var valid = repos.Bind(_ => CheckedQuery.Of(request.Query, settings.Value));
        if (valid.IsError)
        {
            return valid.Error;
        }

        var anchored = await Pinned(await AnchorFor(request, valid.Value, (settings.Value, scrubbers.Value), inputs, cancellationToken).ConfigureAwait(false), (request, repos.Value, settings.Value), (inputs, valid.Value.Read, new MapText(scrubbers.Value)), cancellationToken).ConfigureAwait(false);
        if (anchored.IsError)
        {
            return anchored.Error;
        }

        var (anchoredGraph, terms, miss) = anchored.Value;
        var graph = await WithCodeLeg(anchoredGraph, (request, inputs), (settings.Value, repos.Value, terms), new MapText(scrubbers.Value), cancellationToken).ConfigureAwait(false);
        var deadline = clock.GetUtcNow() + settings.Value.Deadline;
        var catalogSources = terms.Count == 0 ? [] : inputs.Catalog.For(settings.Value, repos.Value, scrubbers.Value).ToList();
        var (sources, degraded) = await WithRecordStore(catalogSources, (settings.Value, repos.Value), (inputs.AsOf, terms), (request, inputs.Map, valid.Value.Read), cancellationToken).ConfigureAwait(false);
        var searched = await WithAnchorRecord(await Search(sources, terms, (deadline, inputs.AsOf), (graph.Pins.Scope, graph.Pins.Skipped), cancellationToken).ConfigureAwait(false), (graph, sources), cancellationToken).ConfigureAwait(false);
        if (catalogSources.Count > 0 && NothingAnswered(searched, graph) && graph.Anchors.Count == 0)
        {
            return NoSourceAnswered(degraded.Concat(searched.Degraded));
        }

        degraded.AddRange(searched.Degraded);
        var fused = await Ranked(searched, (graph, RankerPlan.For(settings.Value.Ranker, inputs.Ranker) with { LibraryModelRoots = settings.Value.LibraryModelRoots }), scrubbers.Value.Egress, degraded, cancellationToken).ConfigureAwait(false);
        var (toRead, matches) = Windowed(fused, request.Query.Window, miss);
        var fetched = await Fetch(toRead, (sources, scrubbers.Value.Ingest), deadline, degraded, cancellationToken).ConfigureAwait(false);
        if (miss is not null && !Answers(fetched, miss.Item.Trim()))
        {
            return Unknown(miss, request.Scope);   // not linked by any sync, and no live record carries that tracker key
        }

        var notes = await AnswerNotes(graph, (fetched.Count, degraded, searched.Notes), cancellationToken).ConfigureAwait(false);
        var versions = await Versions(fetched, sources, deadline, degraded, cancellationToken).ConfigureAwait(false);
        return Assembled(request, (scrubbers.Value.Egress, graph), new RecordPart(fetched, versions, degraded), (notes, matches));
    }

    private ContextResult Assembled(QueryContextRequest request, (IEgressScrubber Egress, GraphPart Graph) scrub, RecordPart part, (IReadOnlyList<string>? Notes, RecordMatches? Matches) answer)
    {
        var built = new ResultAssembly(scrub.Egress, QueryId.From("q_" + ids.NewId().ToString("N", CultureInfo.InvariantCulture)), clock.GetUtcNow())
            .Build(request.Query, part, DemotedLast(scrub.Graph, request.Scope.Repos));
        return built with { Filtered = DemotedFiles.Counts(CodeKeys(scrub.Graph), request.Scope.Repos), Notes = answer.Notes, Matches = answer.Matches };
    }

    // The page of ranked records the caller reads (#3370): no window reads every match (#938). An item question whose key no sync
    // linked reads every match too, because the record that carries the key may rank past the page and the answer would wrongly say unknown.
    private static (List<FusedItem> ToRead, RecordMatches? Matches) Windowed(List<FusedItem> ranked, QueryWindow? window, ItemMiss? miss)
    {
        if (window is null || miss is not null)
        {
            return (ranked, null);
        }

        var page = ranked.Skip(window.Offset).Take(window.Limit).ToList();
        return (page, new RecordMatches(ranked.Count, window.Offset, page.Count));
    }

    private static IEnumerable<NodeKey> CodeKeys(GraphPart graph) =>
        graph.Candidates.Select(c => c.Item.Node).OfType<string>().Select(n => NodeKey.TryFrom(n, out var key) ? key : (NodeKey?)null).OfType<NodeKey>();

    // A demoted file's code item ranks after every other item of the answer (it is still there: a direct read of its node finds it).
    private static GraphPart DemotedLast(GraphPart graph, IReadOnlyList<ContextRepo> repos) =>
        graph with { Candidates = DemotedFiles.Last(graph.Candidates, c => c.Item.Node is { } node && NodeKey.TryFrom(node, out var key) && DemotedCode.IsDemoted(key, repos)) };

    /// <summary>
    /// The anchors and their graph sections, and the terms the sources are searched with. The node shape needs the map
    /// (030 without one, 003 for an unknown name, 037 for an ambiguous one); a text question goes on without it unless it
    /// asked for the draft or the store failed.
    /// </summary>
    private static async ValueTask<Result<(GraphPart Graph, IReadOnlyList<string> Terms)>> Anchored(QueryContextRequest request, CheckedQuery checkedQuery,
        (ContextSettings Settings, Scrubbers Scrubbers) context, IMapProvider graphs, CancellationToken cancellationToken)
    {
        var (settings, scrubbers) = context;
        var (valid, read) = (checkedQuery.Valid, checkedQuery.Read);
        var query = request.Query;
        var reach = CascadeReach.Of(query, settings);
        var map = await graphs.Read(request.Scope, read, cancellationToken).ConfigureAwait(false);
        if (query.Node is { } node)
        {
            var text = new MapText(scrubbers);
            var anchor = map.Bind(m => AnchorMatch.Resolve(m.Graph, node, text.Anchors, request.Scope.Repos, PinContext.AliasPins(settings, request.Scope.Repos, m.Graph)));
            if (anchor.IsError)
            {
                return anchor.Error;
            }

            return (GraphAnswer.Build(map.Value, [anchor.Value], [], reach, text), text.SearchTerms(anchor.Value.Label));
        }

        if (query.Symbol is { } symbol)
        {
            return Symbolic(map, symbol, reach, new MapText(scrubbers));
        }

        if (map.IsError)
        {
            var unanchored = (map.Error.Code == ContextErrors.NoMap.Code && !query.Draft) || map.Error.Code == ContextErrors.UnknownAnchor.Code;
            return unanchored ? (GraphPart.None, valid.Terms) : map.Error;
        }

        var found = AnchorMatch.FromText(map.Value.Graph, query.Text ?? string.Empty, PinContext.AliasPins(settings, request.Scope.Repos, map.Value.Graph));
        var repos = request.Scope.Repos;
        var anchors = found.Anchors.Where(k => !DemotedCode.IsDemoted(k, repos)).Select(map.Value.Graph.Resolve).OfType<GraphNode>().ToList();
        var suggested = found.Suggested.Where(k => !DemotedCode.IsDemoted(k, repos)).ToList();
        return (GraphAnswer.Build(map.Value, anchors, suggested, reach, new MapText(scrubbers)) with { AnchorAliases = found.Aliases }, valid.Terms);
    }

    private static async ValueTask<Result<(GraphPart Graph, IReadOnlyList<string> Terms, ItemMiss? Miss)>> AnchorFor(QueryContextRequest request, CheckedQuery checkedQuery,
        (ContextSettings Settings, Scrubbers Scrubbers) context, PipelineInputs inputs, CancellationToken cancellationToken)
    {
        var (graphs, diffs) = (inputs.Map, inputs.Diff);
        if (request.Query.Item is { } item)
        {
            return await ItemAnchored(request, item, context, (graphs, checkedQuery.Read), cancellationToken).ConfigureAwait(false);
        }

        if (request.Query.Diff is { } diff)
        {
            return diffs is null
                ? ContextErrors.QueryInvalid.With("the diff shape is answered by the live query only")
                : (await diffs.Build(request, diff, checkedQuery.Read, context, cancellationToken).ConfigureAwait(false)).Map(a => (a.Graph, a.Terms, (ItemMiss?)null));
        }

        var anchored = await Anchored(request, checkedQuery, context, graphs, cancellationToken).ConfigureAwait(false);
        return anchored.Map(a => (a.Graph, a.Terms, (ItemMiss?)null));
    }

    private static bool Answers(IReadOnlyList<FetchedRecord> fetched, string item) =>
        fetched.Any(f => string.Equals(f.Item.Key.Value, item, StringComparison.Ordinal) || f.Aliases.Any(a => string.Equals(a.Text, item, StringComparison.Ordinal)));

    /// <summary>
    /// The item shape: the record the key names in the map the caller may read (its mentions and its decisions' targets are the anchors), searched
    /// on its alias and those nodes' names. A key no sync linked is looked up live for a human or a service, and is unknown for a session (spec §3 source rule).
    /// </summary>
    private static async ValueTask<Result<(GraphPart Graph, IReadOnlyList<string> Terms, ItemMiss? Miss)>> ItemAnchored(QueryContextRequest request, string item,
        (ContextSettings Settings, Scrubbers Scrubbers) context, (IMapProvider Graphs, MapRead Read) source, CancellationToken cancellationToken)
    {
        var map = await source.Graphs.Read(request.Scope, source.Read, cancellationToken).ConfigureAwait(false);
        var unmapped = map.IsError && !request.Query.Draft && (string.Equals(map.Error.Code, ContextErrors.NoMap.Code, StringComparison.Ordinal) || string.Equals(map.Error.Code, ContextErrors.UnknownAnchor.Code, StringComparison.Ordinal));   // no map, or nothing of it this session's repo implements
        if (map.IsError && !unmapped)
        {
            return map.Error;
        }

        var record = map.IsError ? null : ItemAnchors.Record(map.Value.Graph, item);
        if (record is null)
        {
            var miss = new ItemMiss(item, map.IsError ? [] : ItemAnchors.Suggest(map.Value.Graph, item.Trim()));
            return request.Scope.Caller.Kind == ContextCallerKind.Session ? Unknown(miss, request.Scope) : (GraphPart.None, QueryRules.Terms(item), miss);
        }

        return FoundItem(request, (map.Value, record), item, context);
    }

    private static (GraphPart Graph, IReadOnlyList<string> Terms, ItemMiss? Miss) FoundItem(QueryContextRequest request, (VisibleMap Map, GraphNode Record) found, string item,
        (ContextSettings Settings, Scrubbers Scrubbers) context)
    {
        var text = new MapText(context.Scrubbers);
        var touched = ItemAnchors.Touched(found.Map.Graph, found.Record);
        var terms = QueryRules.Terms(found.Record.Key.Name).Concat(QueryRules.Terms(item)).Concat(touched.Skip(1).SelectMany(n => text.SearchTerms(n.Label))).Distinct(StringComparer.Ordinal).Take(QueryRules.MaxTerms).ToList();
        var anchor = RecordKey.TryFrom(found.Record.Key.Name, out var recordKey) ? recordKey : (RecordKey?)null;
        return (GraphAnswer.Build(found.Map, touched, [], CascadeReach.Of(request.Query, context.Settings), text) with { AnchorRecord = anchor }, terms, null);
    }

    private static Error Unknown(ItemMiss miss, ContextScope scope) => QueryRules.UnknownItem(miss.Item, miss.Suggested, scope.SyncConfigured);

    /// <summary>One batched version check per source, under what is left of the deadline (spec §8.2 step 8).</summary>
    private async Task<IReadOnlyDictionary<SourceRef, (bool Ran, SourceVersion? Current)>> Versions(IReadOnlyList<FetchedRecord> fetched,
        IReadOnlyList<IContextSource> sources, DateTimeOffset deadline, List<DegradedSource> degraded, CancellationToken ct)
    {
        var checkedRefs = new Dictionary<SourceRef, (bool, SourceVersion?)>();
        var refsOfHits = fetched.SelectMany(f => f.Item.Hits).Select(h => h.Ref).Distinct().ToList();
        var linear = sources.FirstOrDefault(s => s.Describe().Id == _linearLive);
        var linearRefs = linear is null ? [] : refsOfHits.Where(r => r.Source == RecordStoreSource.Id && LinearRecordKeys.IsLinear(r.Canonical)).ToList();
        if (linear is not null && linearRefs.Count > 0 && await CheckLinear(linear, linearRefs, (deadline, checkedRefs), ct).ConfigureAwait(false) is { } failed)   // one batched freshness call for every cited owned Linear record
        {
            degraded.Add(SourceCalls.Degraded(_linearLive, failed, clock.GetUtcNow()));   // a failed check is told, not left as unchecked in silence
        }

        foreach (var group in refsOfHits.Except(linearRefs).GroupBy(r => r.Source))
        {
            var source = sources.First(s => s.Describe().Id == group.Key);   // each ref is checked by its own source
            _ = await CheckBatch(source, [.. group], (deadline, checkedRefs), ct).ConfigureAwait(false);
        }

        return checkedRefs;
    }

    /// <summary>The owned refs name the whole key as their id; the Linear source wants the bare UUID, so it is asked with Linear-shaped refs and the answers are kept under the owned ones.</summary>
    private async Task<Error?> CheckLinear(IContextSource linear, List<SourceRef> owned, (DateTimeOffset Deadline, Dictionary<SourceRef, (bool, SourceVersion?)> Checked) into, CancellationToken ct)
    {
        var asked = new Dictionary<SourceRef, SourceRef>();
        foreach (var reference in owned)
        {
            asked[reference] = LinearRecordKeys.BareId(reference.Canonical) is { } bare ? reference with { Id = bare } : reference;
        }

        var answers = new Dictionary<SourceRef, (bool, SourceVersion?)>();
        var failure = await CheckBatch(linear, [.. asked.Values.Distinct()], (into.Deadline, answers), ct).ConfigureAwait(false);
        foreach (var (reference, shaped) in asked)
        {
            into.Checked[reference] = answers[shaped];
        }

        return failure;
    }

    private async Task<Error?> CheckBatch(IContextSource source, List<SourceRef> refs, (DateTimeOffset Deadline, Dictionary<SourceRef, (bool, SourceVersion?)> Checked) into, CancellationToken ct)
    {
        var left = into.Deadline - clock.GetUtcNow();
        var versions = left <= TimeSpan.Zero
            ? ContextErrors.SourceUnavailable.With("no time left for the version check")
            : await SourceCalls.Within(source, (left, clock), t => source.Versions(refs, t), ct).ConfigureAwait(false);
        for (var i = 0; i < refs.Count; i++)
        {
            into.Checked[refs[i]] = versions.IsSuccess && versions.Value.Count == refs.Count ? (true, versions.Value[i]) : (false, null);
        }

        return versions.IsError ? versions.Error : null;
    }
}
