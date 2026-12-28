using System.Text.Json;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Code;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.ConceptScan;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Eval;
using Aw.Context.Core.Eval.Backtest;
using Aw.Context.Core.Eval.MapQuality;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Graph;
using Aw.Context.Core.History;
using Aw.Context.Core.Lenses;
using Aw.Context.Core.Library;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Map;
using Aw.Context.Core.Pages;
using Aw.Context.Core.Projects;
using Aw.Context.Core.Proposals;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Review;
using Aw.Context.Core.ScopeGraph;
using Aw.Context.Core.Search;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Subgraph;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Context.Core.Vectors;
using Aw.Context.Core.WholeMap;
using Aw.Context.Features.QueryContext;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features;

/// <summary>
/// The facade (spec §4): each method dispatches to its slice; settings are read the same way by all of them. A settings
/// check also builds the scrubbers, so 'profile validate' and approve refuse an extra pattern Redaction refuses.
/// </summary>
internal sealed class ContextEngine(
    IService<QueryContextRequest, ContextResult> query,
    ContextSources sources,
    IScrubberFactory scrubbers,
    IContextMap map,
    ContextGraph graph,
    ContextEval eval,
    ContextReads reads) : IContextEngine
{
    public Result<ContextSettings> CheckSettings(JsonElement? section, IReadOnlyList<ProfileRepoEntry> repos) =>
        SettingsReader.Read(section).Bind(read => scrubbers.For(read.ExtraPatterns)).Bind(_ => SettingsReader.Check(section, repos)).Bind(reads.CheckLibrary);   // the keys, then the patterns, then the repos, then the library's folders

    public ValueTask<Result<ProjectFactsAnswer>> Projects(ProjectFactsRequest request, ContextScope scope, CancellationToken cancellationToken) =>
        reads.Projects(request, scope, cancellationToken);

    public ValueTask<Result<LinearIssuePage>> IssueList(LinearIssueFilter filter, LinearIssueCursor? after, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueList(filter, after, scope, cancellationToken);

    public ValueTask<Result<LinearIssueRow?>> IssueGet(RecordKey key, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueGet(key, scope, cancellationToken);

    public ValueTask<Result<LinearIssueDetail?>> IssueGet(LinearIssueKey key, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueGet(key, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearIssueTitle>>> IssueTitles(int limit, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueTitles(limit, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearSubtask>>> IssueSubtasks(IReadOnlyList<string> identifiers, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueSubtasks(identifiers, scope, cancellationToken);

    public ValueTask<Result<LinearIssueCounts>> IssueCounts(LinearIssueFilter filter, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueCounts(filter, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearCommentRow>>> IssueComments(RecordKey key, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueComments(key, scope, cancellationToken);

    public ValueTask<Result<UserRef?>> LinearViewer(CancellationToken cancellationToken) => reads.LinearViewer(cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<ExternalId, string>>> ProjectTitles(IReadOnlyList<ExternalId> projects, ContextScope scope, CancellationToken cancellationToken) =>
        reads.ProjectTitles(projects, scope, cancellationToken);

    public ValueTask<Result<string?>> WorkspaceUrlKey(ContextScope scope, CancellationToken cancellationToken) =>
        reads.WorkspaceUrlKey(scope, cancellationToken);

    public ValueTask<Result<LinearTeamLookups?>> IssueLookups(string team, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueLookups(team, scope, cancellationToken);

    public ValueTask<Result<LinearSince>> IssueSince(DateTimeOffset marker, ExternalId viewer, ContextScope scope, CancellationToken cancellationToken) =>
        reads.IssueSince(marker, viewer, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken) => reads.OpenPulls(audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken) => reads.StoredPulls(keys, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryDoc>>> ListDocs(LibraryDocFilter filter, AudienceScope audience, CancellationToken cancellationToken) => reads.Library.ListDocs(filter, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<string, IReadOnlyList<LibraryDoc>>>> DocsNaming(IReadOnlyList<string> issueKeys, AudienceScope audience, CancellationToken cancellationToken) =>
        reads.Library.DocsNaming(issueKeys, audience, cancellationToken);

    public ValueTask<Result<LibraryDoc?>> GetDoc(RecordKey key, AudienceScope audience, CancellationToken cancellationToken) => reads.Library.GetDoc(key, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryItem>>> Items(RecordKey docKey, AudienceScope audience, CancellationToken cancellationToken) => reads.Library.Items(docKey, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryRefResolution>>> Resolve(IReadOnlyList<string> refs, string? repo, AudienceScope audience, CancellationToken cancellationToken) =>
        reads.Library.Resolve(refs, repo, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryClaim>>> Claims(RecordKey prKey, AudienceScope audience, CancellationToken cancellationToken) => reads.Library.Claims(prKey, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<RecordKey, IReadOnlyList<LibraryClaim>>>> Claims(IReadOnlyList<RecordKey> prKeys, AudienceScope audience, CancellationToken cancellationToken) => reads.Library.Claims(prKeys, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryClaim>>> ClaimsOn(RecordKey docKey, AudienceScope audience, CancellationToken cancellationToken) => reads.Library.ClaimsOn(docKey, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryRootStatus>>> Roots(ContextScope scope, CancellationToken cancellationToken) => reads.Library.Roots(scope, cancellationToken);

    public ValueTask<Result<ContextResult>> Query(ContextQuery query1, ContextScope scope, CancellationToken cancellationToken) =>
        query.Handle(new QueryContextRequest(query1, scope), cancellationToken);

    public ValueTask<Result<SourcesView>> Sources(ContextScope scope, CancellationToken cancellationToken) =>
        sources.Status(scope, cancellationToken);

    public ValueTask<Result<bool>> HasSyncGap(ContextScope scope, CancellationToken cancellationToken) =>
        sources.HasSyncGap(scope, cancellationToken);

    public ValueTask<Result<RefreshReport>> Refresh(ContextScope scope, CancellationToken cancellationToken) =>
        sources.Refresh(scope, cancellationToken);

    public ValueTask<Result<SyncReport>> Sync(string? source, ContextScope scope, CancellationToken cancellationToken) => sources.Sync(source, scope, cancellationToken);

    public ValueTask<Result<EmbedRecordsReport>> Embed(EmbedRecordsRequest request, ContextScope scope, CancellationToken cancellationToken) => sources.Embed(request, cancellationToken);

    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, CancellationToken cancellationToken) => sources.Tick(scope, cancellationToken);

    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, SourceId source, CancellationToken cancellationToken) => sources.Tick(scope, source, cancellationToken);

    public ValueTask<Result<IReadOnlyList<SourceProgress>>> Progress(ContextScope scope, CancellationToken cancellationToken) => sources.Progress(scope, cancellationToken);

    public ValueTask<Result<SourceProgress?>> LinearProgress(ContextScope scope, CancellationToken cancellationToken) => sources.LinearProgress(scope, cancellationToken);

    public ValueTask<Result<ConceptStatus>> ConceptStatus(ContextScope scope, CancellationToken cancellationToken) => sources.ConceptStatus(scope, cancellationToken);

    public ValueTask<Result<SourceCounts>> Counts(SourceId source, CancellationToken cancellationToken) => sources.Counts(source, cancellationToken);

    public ValueTask<Result<DecisionReport>> Decide(ContextScope scope, CancellationToken cancellationToken) => sources.Decide(scope, cancellationToken);

    public ValueTask<Result<int>> Purge(SourceId source, CancellationToken cancellationToken) => sources.Purge(source, cancellationToken);

    public ValueTask<Result<ProbeRun>> EvalProbes(string? file, Func<ProbeCase, CancellationToken, ValueTask<Result<ContextResult>>> ask, CancellationToken cancellationToken) =>
        eval.Probes(file, ask, cancellationToken);

    public ValueTask<Result<BacktestRun>> EvalBacktest(BacktestRequest request, CancellationToken cancellationToken) => eval.Backtest(request, cancellationToken);

    public ValueTask<Result<MapQualityRun>> EvalMap(MapQualityRequest request, CancellationToken cancellationToken) => eval.Map(request, cancellationToken);

    public ValueTask<Result<EvalPurgeReport>> EvalPurge(EvalPurgeRequest request, CancellationToken cancellationToken) => eval.Purge(request, cancellationToken);

    public ValueTask<Result<HistoryView>> History(IReadOnlyList<string> anchors, HistoryWindow window, MapRead read, ContextScope scope, CancellationToken cancellationToken) =>
        graph.History(anchors, window, read, scope, cancellationToken);

    public ValueTask<Result<NodeView>> ShowNode(string key, ContextScope scope, CancellationToken cancellationToken) => graph.ShowNode(key, scope, cancellationToken);

    public ValueTask<Result<NeighborsView>> Neighbors(string key, int? depth, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Neighbors(key, depth, scope, cancellationToken);

    public ValueTask<Result<PathView>> Path(string from, string to, ContextScope scope, CancellationToken cancellationToken) => graph.Path(from, to, scope, cancellationToken);

    public ValueTask<Result<MapFilePreview>> PreviewMap(string path, ContextScope scope, CancellationToken cancellationToken) =>
        map.PreviewMap(path, scope, cancellationToken);

    public ValueTask<Result<MapImported>> ImportMap(string path, string confirmedHash, ContextScope scope, CancellationToken cancellationToken) =>
        map.ImportMap(path, confirmedHash, scope, cancellationToken);

    public ValueTask<Result<MapExported>> ExportMap(string? path, ContextScope scope, CancellationToken cancellationToken) =>
        map.ExportMap(path, scope, cancellationToken);

    public ValueTask<Result<MapStatusView>> MapStatus(string? anchor, ContextScope scope, CancellationToken cancellationToken) => map.MapStatus(anchor, scope, cancellationToken);

    public ValueTask<Result<MapHealth>> CheckMap(ContextScope? scope, CancellationToken cancellationToken) => map.CheckMap(scope, cancellationToken);

    public ValueTask<Result<MapChecksView>> MapStructure(MapChecksSource source, IProgress<string>? progress, ContextScope scope, CancellationToken cancellationToken) => map.MapStructure(source, progress, scope, cancellationToken);

    public ValueTask<Result<MapHealth>> CheckRetention(CancellationToken cancellationToken) => map.CheckRetention(cancellationToken);

    public ValueTask<Result<MapHealth>> CheckStore(CancellationToken cancellationToken) => map.CheckStore(cancellationToken);

    public ValueTask<Result<StoreUpkeep?>> Upkeep(CancellationToken cancellationToken) => map.Upkeep(cancellationToken);

    public ValueTask<Result<PurgeReport>> PurgeExpired(CancellationToken cancellationToken) => map.PurgeExpired(cancellationToken);

    public ValueTask<Result<MapBuildReport>> BuildMap(IProgress<string>? progress, ContextScope scope, CancellationToken cancellationToken) =>
        map.BuildMap(progress, scope, cancellationToken);

    public ValueTask<Result<ReviewQueueView>> ReviewQueue(int? limit, ContextScope scope, CancellationToken cancellationToken) => map.ReviewQueue(limit, scope, cancellationToken);

    public ValueTask<Result<ReviewResult>> ApplyReview(ReviewDecision decision, ContextScope scope, CancellationToken cancellationToken) =>
        map.ApplyReview(decision, scope, cancellationToken);

    public ValueTask<Result<ReviewHistoryView>> ReviewHistory(int? limit, ContextScope scope, CancellationToken cancellationToken) => map.ReviewHistory(limit, scope, cancellationToken);

    public ValueTask<Result<ReviewExported>> ExportReview(string? path, ContextScope scope, CancellationToken cancellationToken) =>
        map.ExportReview(path, scope, cancellationToken);

    public ValueTask<Result<ReviewFilePreview>> PreviewReviewFile(string path, ContextScope scope, CancellationToken cancellationToken) =>
        map.PreviewReviewFile(path, scope, cancellationToken);

    public ValueTask<Result<ReviewResult>> ApplyReviewFile(string path, ContextScope scope, CancellationToken cancellationToken) =>
        map.ApplyReviewFile(path, scope, cancellationToken);

    public ValueTask<Result<MapPromoted>> Promote(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => map.Promote(scope, cancellationToken, expectedVersion);

    public ValueTask<Result<CleanupReport>> CleanDraft(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => map.CleanDraft(scope, cancellationToken, expectedVersion);

    public ValueTask<Result<ConceptScanReport>> ScanConcepts(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => map.ScanConcepts(scope, cancellationToken, expectedVersion);

    public ValueTask<Result<MapPublishState>> Held(ContextScope scope, CancellationToken cancellationToken) => map.Held(scope, cancellationToken);

    public ValueTask<Result<MapHold>> Hold(MapHold hold, ContextScope scope, CancellationToken cancellationToken) => map.Hold(hold, scope, cancellationToken);

    public ValueTask<Result<Unit>> Release(int version, ContextScope scope, CancellationToken cancellationToken) => map.Release(version, scope, cancellationToken);

    public ValueTask<Result<MapPublishView>> PublishStatus(ContextScope scope, CancellationToken cancellationToken) => map.PublishStatus(scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<PinMove>>> PinMoves(MapVersion from, MapVersion to, ContextScope scope, CancellationToken cancellationToken) => map.PinMoves(from, to, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<RepoHead>>> MapHeads(ContextScope scope, CancellationToken cancellationToken) =>
        reads.Heads(scope, cancellationToken);

    public ValueTask<Result<RelinkPinAliasesResult>> RelinkPinAliases(ContextScope scope, CancellationToken cancellationToken) =>
        reads.RelinkPinAliases(scope, cancellationToken);

    public ValueTask<Result<ProposeResult>> Propose(ScopeProposal proposal, ContextScope scope, CancellationToken cancellationToken) =>
        map.Propose(proposal, scope, cancellationToken);

    public ValueTask<Result<ProposalsView>> Proposals(string run, ContextScope scope, CancellationToken cancellationToken) => map.Proposals(run, scope, cancellationToken);

    public ValueTask<Result<LensesView>> Lenses(string anchor, MapRead read, int? depth, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Lenses(anchor, read, depth, scope, cancellationToken);

    public ValueTask<Result<LensesSetView>> LensesOf(IReadOnlyList<string> anchors, MapRead read, int? depth, ContextScope scope, CancellationToken cancellationToken) =>
        graph.LensesOf(anchors, read, depth, scope, cancellationToken);

    public ValueTask<Result<SubgraphView>> Subgraph(SubgraphQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Subgraph(query, scope, cancellationToken);

    public ValueTask<Result<CodeView>> Code(IReadOnlyList<string> anchors, bool draft, string? mapVersion, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Code(anchors, draft, mapVersion, scope, cancellationToken);

    public ValueTask<Result<LensesView>> Lenses(string anchor, MapRead read, LensRange range, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Lenses(anchor, read, range, scope, cancellationToken);

    public ValueTask<Result<LensesSetView>> LensesOf(IReadOnlyList<string> anchors, MapRead read, LensRange range, ContextScope scope, CancellationToken cancellationToken) =>
        graph.LensesOf(anchors, read, range, scope, cancellationToken);

    public ValueTask<Result<WholeMapView>> WholeMap(WholeMapQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.WholeMap(query, scope, cancellationToken);

    public ValueTask<Result<MapSearchView>> Search(MapSearchQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Search(query, scope, cancellationToken);

    public ValueTask<Result<FileMapView>> FileMap(FileMapQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.FileMap(query, scope, cancellationToken);

    public ValueTask<Result<ScopeGraphView>> ScopeGraph(ScopeGraphQuery graphQuery, ContextScope scope, CancellationToken cancellationToken) =>
        graph.ScopeGraph(graphQuery, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<GraphRead>>> GraphReads(string instanceAddress, string runToken, CancellationToken cancellationToken) =>
        graph.GraphReads(instanceAddress, runToken, cancellationToken);

    public ValueTask<Result<bool>> RememberScopeGraph(string instanceAddress, ScopeGraphView view, CancellationToken cancellationToken) =>
        graph.RememberScopeGraph(instanceAddress, view, cancellationToken);

    public ValueTask<Result<GraphRead>> ReadInScopeGraph(string instanceAddress, string runToken, GraphRead read, CancellationToken cancellationToken) =>
        graph.ReadInScopeGraph(instanceAddress, runToken, read, cancellationToken);

    public ValueTask<Result<ConceptsView>> Concepts(ConceptsQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Concepts(query, scope, cancellationToken);

    public ValueTask<Result<ConceptMembersView>> ConceptMembers(ConceptMembersQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.ConceptMembers(query, scope, cancellationToken);

    public ValueTask<Result<ConceptGlossaryView>> ConceptGlossary(ConceptGlossaryQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.ConceptGlossary(query, scope, cancellationToken);

    public ValueTask<Result<PagesView>> Pages(PagesQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.Pages(query, scope, cancellationToken);

    public ValueTask<Result<MapHealth>> CheckPages(ContextScope? scope, CancellationToken cancellationToken) =>
        graph.CheckPages(scope, cancellationToken);

    public ValueTask<Result<PinSuggestView>> PinSuggest(PinSuggestQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        graph.PinSuggest(query, scope, cancellationToken);

    public ValueTask<Result<PageMapFacts>> PageFacts(ContextScope scope, CancellationToken cancellationToken) =>
        graph.PageFacts(scope, cancellationToken);
}
