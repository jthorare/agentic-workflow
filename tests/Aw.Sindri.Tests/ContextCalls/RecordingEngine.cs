using System.Diagnostics;
using System.Text.Json;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Code;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.ConceptScan;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Eval;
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
using Aw.Context.Core.Vectors;
using Aw.Context.Core.WholeMap;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>
/// Wraps the host's real context engine and records, for each query, the engine caller Sindri built and the span the call
/// ran inside, so a test can show an MCP call took the same query chain as the HTTP route.
/// </summary>
internal sealed class RecordingEngine(IContextEngine inner, List<(ContextCaller Caller, string? Span)> calls, Func<Context.Core.Eval.Backtest.BacktestRequest, CancellationToken, ValueTask<Result<Context.Core.Eval.Backtest.BacktestRun>>>? backtest = null, Action? beforeQueue = null, Func<ContextScope, ValueTask>? beforePromote = null, Func<PagesQuery, ContextScope, Result<PagesView>>? pages = null) : IContextEngine
{
    /// <summary>Replaces the registered engine with one that records into <paramref name="calls"/>.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="calls">Receives each recorded call.</param>
    /// <param name="backtest">Answers EvalBacktest instead of the real engine (a backtest needs a git history and a brief source), or null.</param>
    /// <param name="beforeQueue">Runs before each review-queue read (a test moves the clock there to stand for a slow queue build), or null.</param>
    /// <param name="beforePromote">Runs before each promote, with its scope (a test replaces the draft there, as a refresh would between the publish check and the promote), or null.</param>
    /// <param name="pages">Answers the pages read instead of the real engine (the page tests give the answer they need), or null.</param>
    public static void Install(IServiceCollection services, List<(ContextCaller Caller, string? Span)> calls, Func<Context.Core.Eval.Backtest.BacktestRequest, CancellationToken, ValueTask<Result<Context.Core.Eval.Backtest.BacktestRun>>>? backtest = null, Action? beforeQueue = null, Func<ContextScope, ValueTask>? beforePromote = null, Func<PagesQuery, ContextScope, Result<PagesView>>? pages = null)
    {
        var original = services.Last(d => d.ServiceType == typeof(IContextEngine));
        _ = services.Remove(original);
        services.Add(new ServiceDescriptor(typeof(IContextEngine), sp => new RecordingEngine(Resolve(original, sp), calls, backtest, beforeQueue, beforePromote, pages), original.Lifetime));
    }

    public Result<ContextSettings> CheckSettings(JsonElement? section, IReadOnlyList<ProfileRepoEntry> repos) => inner.CheckSettings(section, repos);

    public ValueTask<Result<ContextResult>> Query(ContextQuery query, ContextScope scope, CancellationToken cancellationToken)
    {
        lock (calls)
        {
            calls.Add((scope.Caller, Activity.Current?.DisplayName));
        }

        return inner.Query(query, scope, cancellationToken);
    }

    public ValueTask<Result<ScopeGraphView>> ScopeGraph(ScopeGraphQuery query, ContextScope scope, CancellationToken cancellationToken) => inner.ScopeGraph(query, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<GraphRead>>> GraphReads(string instanceAddress, string runToken, CancellationToken cancellationToken) => inner.GraphReads(instanceAddress, runToken, cancellationToken);

    public ValueTask<Result<bool>> RememberScopeGraph(string instanceAddress, ScopeGraphView view, CancellationToken cancellationToken) => inner.RememberScopeGraph(instanceAddress, view, cancellationToken);

    public ValueTask<Result<GraphRead>> ReadInScopeGraph(string instanceAddress, string runToken, GraphRead read, CancellationToken cancellationToken) => inner.ReadInScopeGraph(instanceAddress, runToken, read, cancellationToken);

    public ValueTask<Result<SourcesView>> Sources(ContextScope scope, CancellationToken cancellationToken) => inner.Sources(scope, cancellationToken);

    public ValueTask<Result<bool>> HasSyncGap(ContextScope scope, CancellationToken cancellationToken) => inner.HasSyncGap(scope, cancellationToken);

    public ValueTask<Result<RefreshReport>> Refresh(ContextScope scope, CancellationToken cancellationToken) => inner.Refresh(scope, cancellationToken);

    public ValueTask<Result<SyncReport>> Sync(string? source, ContextScope scope, CancellationToken cancellationToken) => inner.Sync(source, scope, cancellationToken);

    public ValueTask<Result<ProjectFactsAnswer>> Projects(ProjectFactsRequest request, ContextScope scope, CancellationToken cancellationToken) => inner.Projects(request, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken) => inner.OpenPulls(audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken) => inner.StoredPulls(keys, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryDoc>>> ListDocs(LibraryDocFilter filter, AudienceScope audience, CancellationToken cancellationToken) => inner.ListDocs(filter, audience, cancellationToken);

    public ValueTask<Result<LibraryDoc?>> GetDoc(RecordKey key, AudienceScope audience, CancellationToken cancellationToken) => inner.GetDoc(key, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryItem>>> Items(RecordKey docKey, AudienceScope audience, CancellationToken cancellationToken) => inner.Items(docKey, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryRefResolution>>> Resolve(IReadOnlyList<string> refs, string? repo, AudienceScope audience, CancellationToken cancellationToken) => inner.Resolve(refs, repo, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<RecordKey, IReadOnlyList<LibraryClaim>>>> Claims(IReadOnlyList<RecordKey> prKeys, AudienceScope audience, CancellationToken cancellationToken) => inner.Claims(prKeys, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryClaim>>> Claims(RecordKey prKey, AudienceScope audience, CancellationToken cancellationToken) => inner.Claims(prKey, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryClaim>>> ClaimsOn(RecordKey docKey, AudienceScope audience, CancellationToken cancellationToken) => inner.ClaimsOn(docKey, audience, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LibraryRootStatus>>> Roots(ContextScope scope, CancellationToken cancellationToken) => inner.Roots(scope, cancellationToken);

    public ValueTask<Result<LinearIssuePage>> IssueList(LinearIssueFilter filter, LinearIssueCursor? after, ContextScope scope, CancellationToken cancellationToken) => inner.IssueList(filter, after, scope, cancellationToken);

    public ValueTask<Result<LinearIssueDetail?>> IssueGet(LinearIssueKey key, ContextScope scope, CancellationToken cancellationToken) => inner.IssueGet(key, scope, cancellationToken);

    public ValueTask<Result<LinearIssueCounts>> IssueCounts(LinearIssueFilter filter, ContextScope scope, CancellationToken cancellationToken) => inner.IssueCounts(filter, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<string, IReadOnlyList<LibraryDoc>>>> DocsNaming(IReadOnlyList<string> issueKeys, AudienceScope audience, CancellationToken cancellationToken) => inner.DocsNaming(issueKeys, audience, cancellationToken);

    public ValueTask<Result<LinearIssueRow?>> IssueGet(RecordKey key, ContextScope scope, CancellationToken cancellationToken) => inner.IssueGet(key, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearCommentRow>>> IssueComments(RecordKey key, ContextScope scope, CancellationToken cancellationToken) => inner.IssueComments(key, scope, cancellationToken);

    public ValueTask<Result<UserRef?>> LinearViewer(CancellationToken cancellationToken) => inner.LinearViewer(cancellationToken);

    public ValueTask<Result<IReadOnlyDictionary<ExternalId, string>>> ProjectTitles(IReadOnlyList<ExternalId> projects, ContextScope scope, CancellationToken cancellationToken) => inner.ProjectTitles(projects, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearIssueTitle>>> IssueTitles(int limit, ContextScope scope, CancellationToken cancellationToken) => inner.IssueTitles(limit, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<LinearSubtask>>> IssueSubtasks(IReadOnlyList<string> identifiers, ContextScope scope, CancellationToken cancellationToken) => inner.IssueSubtasks(identifiers, scope, cancellationToken);

    public ValueTask<Result<string?>> WorkspaceUrlKey(ContextScope scope, CancellationToken cancellationToken) => inner.WorkspaceUrlKey(scope, cancellationToken);

    public ValueTask<Result<LinearTeamLookups?>> IssueLookups(string team, ContextScope scope, CancellationToken cancellationToken) => inner.IssueLookups(team, scope, cancellationToken);

    public ValueTask<Result<LinearSince>> IssueSince(DateTimeOffset marker, ExternalId viewer, ContextScope scope, CancellationToken cancellationToken) => inner.IssueSince(marker, viewer, scope, cancellationToken);

    public ValueTask<Result<EmbedRecordsReport>> Embed(EmbedRecordsRequest request, ContextScope scope, CancellationToken cancellationToken) => inner.Embed(request, scope, cancellationToken);

    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, CancellationToken cancellationToken) => inner.Tick(scope, cancellationToken);

    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, SourceId source, CancellationToken cancellationToken) => inner.Tick(scope, source, cancellationToken);

    public ValueTask<Result<DecisionReport>> Decide(ContextScope scope, CancellationToken cancellationToken) => inner.Decide(scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<SourceProgress>>> Progress(ContextScope scope, CancellationToken cancellationToken) => inner.Progress(scope, cancellationToken);

    public ValueTask<Result<SourceProgress?>> LinearProgress(ContextScope scope, CancellationToken cancellationToken) => inner.LinearProgress(scope, cancellationToken);

    public ValueTask<Result<ConceptStatus>> ConceptStatus(ContextScope scope, CancellationToken cancellationToken) => inner.ConceptStatus(scope, cancellationToken);

    public ValueTask<Result<SourceCounts>> Counts(SourceId source, CancellationToken cancellationToken) => inner.Counts(source, cancellationToken);

    public ValueTask<Result<int>> Purge(SourceId source, CancellationToken cancellationToken) => inner.Purge(source, cancellationToken);

    public ValueTask<Result<MapFilePreview>> PreviewMap(string path, ContextScope scope, CancellationToken cancellationToken) => inner.PreviewMap(path, scope, cancellationToken);

    public ValueTask<Result<MapImported>> ImportMap(string path, string confirmedHash, ContextScope scope, CancellationToken cancellationToken) =>
        inner.ImportMap(path, confirmedHash, scope, cancellationToken);

    public ValueTask<Result<MapExported>> ExportMap(string? path, ContextScope scope, CancellationToken cancellationToken) => inner.ExportMap(path, scope, cancellationToken);

    public ValueTask<Result<MapStatusView>> MapStatus(string? anchor, ContextScope scope, CancellationToken cancellationToken) => inner.MapStatus(anchor, scope, cancellationToken);

    public ValueTask<Result<ProbeRun>> EvalProbes(string? file, Func<ProbeCase, CancellationToken, ValueTask<Result<ContextResult>>> ask, CancellationToken cancellationToken) =>
        inner.EvalProbes(file, ask, cancellationToken);

    public ValueTask<Result<Context.Core.Eval.Backtest.BacktestRun>> EvalBacktest(Context.Core.Eval.Backtest.BacktestRequest request, CancellationToken cancellationToken) =>
        backtest is null ? inner.EvalBacktest(request, cancellationToken) : backtest(request, cancellationToken);

    public ValueTask<Result<Context.Core.Eval.MapQuality.MapQualityRun>> EvalMap(Context.Core.Eval.MapQuality.MapQualityRequest request, CancellationToken cancellationToken) =>
        inner.EvalMap(request, cancellationToken);

    public ValueTask<Result<Context.Core.Eval.Backtest.EvalPurgeReport>> EvalPurge(Context.Core.Eval.MapQuality.EvalPurgeRequest request, CancellationToken cancellationToken) =>
        inner.EvalPurge(request, cancellationToken);

    public ValueTask<Result<NodeView>> ShowNode(string key, ContextScope scope, CancellationToken cancellationToken) => inner.ShowNode(key, scope, cancellationToken);

    public ValueTask<Result<NeighborsView>> Neighbors(string key, int? depth, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Neighbors(key, depth, scope, cancellationToken);

    public ValueTask<Result<PathView>> Path(string from, string to, ContextScope scope, CancellationToken cancellationToken) => inner.Path(from, to, scope, cancellationToken);

    public ValueTask<Result<MapBuildReport>> BuildMap(IProgress<string>? progress, ContextScope scope, CancellationToken cancellationToken) =>
        inner.BuildMap(progress, scope, cancellationToken);

    public ValueTask<Result<ReviewQueueView>> ReviewQueue(int? limit, ContextScope scope, CancellationToken cancellationToken)
    {
        beforeQueue?.Invoke();
        return inner.ReviewQueue(limit, scope, cancellationToken);
    }

    public ValueTask<Result<ReviewResult>> ApplyReview(ReviewDecision decision, ContextScope scope, CancellationToken cancellationToken) =>
        inner.ApplyReview(decision, scope, cancellationToken);

    public ValueTask<Result<ReviewExported>> ExportReview(string? path, ContextScope scope, CancellationToken cancellationToken) =>
        inner.ExportReview(path, scope, cancellationToken);

    public ValueTask<Result<ReviewResult>> ApplyReviewFile(string path, ContextScope scope, CancellationToken cancellationToken) =>
        inner.ApplyReviewFile(path, scope, cancellationToken);

    public ValueTask<Result<ReviewHistoryView>> ReviewHistory(int? limit, ContextScope scope, CancellationToken cancellationToken) => inner.ReviewHistory(limit, scope, cancellationToken);

    public ValueTask<Result<ReviewFilePreview>> PreviewReviewFile(string path, ContextScope scope, CancellationToken cancellationToken) => inner.PreviewReviewFile(path, scope, cancellationToken);

    public async ValueTask<Result<MapPromoted>> Promote(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null)
    {
        if (beforePromote is not null)
        {
            await beforePromote(scope).ConfigureAwait(false);
        }

        return await inner.Promote(scope, cancellationToken, expectedVersion).ConfigureAwait(false);
    }

    public ValueTask<Result<CleanupReport>> CleanDraft(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => inner.CleanDraft(scope, cancellationToken, expectedVersion);

    public ValueTask<Result<ConceptScanReport>> ScanConcepts(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => inner.ScanConcepts(scope, cancellationToken, expectedVersion);

    public ValueTask<Result<MapPublishState>> Held(ContextScope scope, CancellationToken cancellationToken) => inner.Held(scope, cancellationToken);

    public ValueTask<Result<MapHold>> Hold(MapHold hold, ContextScope scope, CancellationToken cancellationToken) => inner.Hold(hold, scope, cancellationToken);

    public ValueTask<Result<Unit>> Release(int version, ContextScope scope, CancellationToken cancellationToken) => inner.Release(version, scope, cancellationToken);

    public ValueTask<Result<MapPublishView>> PublishStatus(ContextScope scope, CancellationToken cancellationToken) => inner.PublishStatus(scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<PinMove>>> PinMoves(MapVersion from, MapVersion to, ContextScope scope, CancellationToken cancellationToken) => inner.PinMoves(from, to, scope, cancellationToken);

    public ValueTask<Result<IReadOnlyList<RepoHead>>> MapHeads(ContextScope scope, CancellationToken cancellationToken) => inner.MapHeads(scope, cancellationToken);

    public ValueTask<Result<RelinkPinAliasesResult>> RelinkPinAliases(ContextScope scope, CancellationToken cancellationToken) => inner.RelinkPinAliases(scope, cancellationToken);

    public ValueTask<Result<ProposeResult>> Propose(ScopeProposal proposal, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Propose(proposal, scope, cancellationToken);

    public ValueTask<Result<ProposalsView>> Proposals(string run, ContextScope scope, CancellationToken cancellationToken) => inner.Proposals(run, scope, cancellationToken);

    public ValueTask<Result<LensesView>> Lenses(string anchor, MapRead read, int? depth, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Lenses(anchor, read, depth, scope, cancellationToken);

    public ValueTask<Result<LensesSetView>> LensesOf(IReadOnlyList<string> anchors, MapRead read, int? depth, ContextScope scope, CancellationToken cancellationToken) =>
        inner.LensesOf(anchors, read, depth, scope, cancellationToken);

    public ValueTask<Result<SubgraphView>> Subgraph(SubgraphQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Subgraph(query, scope, cancellationToken);

    public ValueTask<Result<CodeView>> Code(IReadOnlyList<string> anchors, bool draft, string? mapVersion, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Code(anchors, draft, mapVersion, scope, cancellationToken);

    public ValueTask<Result<HistoryView>> History(IReadOnlyList<string> anchors, HistoryWindow window, MapRead read, ContextScope scope, CancellationToken cancellationToken) =>
        inner.History(anchors, window, read, scope, cancellationToken);

    public ValueTask<Result<LensesView>> Lenses(string anchor, MapRead read, LensRange range, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Lenses(anchor, read, range, scope, cancellationToken);

    public ValueTask<Result<LensesSetView>> LensesOf(IReadOnlyList<string> anchors, MapRead read, LensRange range, ContextScope scope, CancellationToken cancellationToken) =>
        inner.LensesOf(anchors, read, range, scope, cancellationToken);

    public ValueTask<Result<WholeMapView>> WholeMap(WholeMapQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.WholeMap(query, scope, cancellationToken);

    public ValueTask<Result<MapSearchView>> Search(MapSearchQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Search(query, scope, cancellationToken);

    public ValueTask<Result<FileMapView>> FileMap(FileMapQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.FileMap(query, scope, cancellationToken);

    public ValueTask<Result<ConceptsView>> Concepts(ConceptsQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.Concepts(query, scope, cancellationToken);

    public ValueTask<Result<ConceptMembersView>> ConceptMembers(ConceptMembersQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.ConceptMembers(query, scope, cancellationToken);

    public ValueTask<Result<ConceptGlossaryView>> ConceptGlossary(ConceptGlossaryQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.ConceptGlossary(query, scope, cancellationToken);

    public ValueTask<Result<PagesView>> Pages(PagesQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        pages is null ? inner.Pages(query, scope, cancellationToken) : ValueTask.FromResult(pages(query, scope));

    public ValueTask<Result<MapHealth>> CheckPages(ContextScope? scope, CancellationToken cancellationToken) => inner.CheckPages(scope, cancellationToken);

    public ValueTask<Result<PinSuggestView>> PinSuggest(PinSuggestQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        inner.PinSuggest(query, scope, cancellationToken);

    public ValueTask<Result<PageMapFacts>> PageFacts(ContextScope scope, CancellationToken cancellationToken) => inner.PageFacts(scope, cancellationToken);

    public ValueTask<Result<MapHealth>> CheckMap(ContextScope? scope, CancellationToken cancellationToken) => inner.CheckMap(scope, cancellationToken);

    public ValueTask<Result<MapChecksView>> MapStructure(MapChecksSource source, IProgress<string>? progress, ContextScope scope, CancellationToken cancellationToken) => inner.MapStructure(source, progress, scope, cancellationToken);

    public ValueTask<Result<MapHealth>> CheckRetention(CancellationToken cancellationToken) => inner.CheckRetention(cancellationToken);

    public ValueTask<Result<MapHealth>> CheckStore(CancellationToken cancellationToken) => inner.CheckStore(cancellationToken);

    public ValueTask<Result<StoreUpkeep?>> Upkeep(CancellationToken cancellationToken) => inner.Upkeep(cancellationToken);

    public ValueTask<Result<PurgeReport>> PurgeExpired(CancellationToken cancellationToken) => inner.PurgeExpired(cancellationToken);

    private static IContextEngine Resolve(ServiceDescriptor original, IServiceProvider services) =>
        (IContextEngine)(original.ImplementationInstance
            ?? original.ImplementationFactory?.Invoke(services)
            ?? ActivatorUtilities.CreateInstance(services, original.ImplementationType!));   // why: a descriptor has one of the three
}
