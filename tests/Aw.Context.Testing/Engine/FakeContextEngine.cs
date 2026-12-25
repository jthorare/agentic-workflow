using System.Text.Json;
using Aw.Context.Core;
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
using Aw.Context.Core.Vectors;
using Aw.Context.Core.WholeMap;
using Aw.Kernel;

namespace Aw.Context.Testing.Engine;

/// <summary>
/// The in-memory <see cref="IContextEngine"/>, for callers (Sindri's tests) that don't query context: it checks settings with the engine's own
/// pure rules (SettingsReader, ScopeRules for the repos) and the extra scrub patterns with <see cref="FakeScrubberFactory"/>, and answers every query or refresh with SND-CONTEXT-011. It
/// passes ContextEngineContract. The real engine and its fakes
/// are tested in Aw.Context.Tests.
/// </summary>
public sealed class FakeContextEngine : IContextEngine
{
    private readonly FakeScrubberFactory _scrubbers = new();

    private readonly ProbeSet? _probes;

    private readonly Func<EmbedRecordsRequest, Result<EmbedRecordsReport>>? _embed;

    private readonly Func<Result<StoreUpkeep?>>? _upkeep;

    private readonly Result<IReadOnlyList<LibraryRootStatus>>? _roots;

    private FakeContextEngine(ProbeSet? probes, Func<EmbedRecordsRequest, Result<EmbedRecordsReport>>? embed = null, Func<Result<StoreUpkeep?>>? upkeep = null, Result<IReadOnlyList<LibraryRootStatus>>? roots = null)
    {
        _probes = probes;
        _embed = embed;
        _upkeep = upkeep;
        _roots = roots;
    }

    /// <summary>The one instance, with no probe file.</summary>
    public static FakeContextEngine Instance { get; } = new(probes: null);

    /// <summary>An engine like <see cref="Instance"/> whose probe file is <paramref name="probes"/>: a run asks its questions through the caller's delegate and scores them with the real runner (nothing is saved).</summary>
    /// <param name="probes">The probes of the file.</param>
    /// <returns>The engine.</returns>
    public static FakeContextEngine WithProbes(ProbeSet probes) => new(probes);

    /// <summary>An engine like <see cref="Instance"/> whose library roots read as <paramref name="roots"/> (the statuses, or the error of a store that can't be read).</summary>
    /// <param name="roots">What <see cref="Roots"/> answers.</param>
    /// <returns>The engine.</returns>
    public static FakeContextEngine WithLibraryRoots(Result<IReadOnlyList<LibraryRootStatus>> roots) => new(probes: null, roots: roots);

    /// <summary>An engine like <see cref="Instance"/> whose embed runs answer with <paramref name="embed"/> (a report, or the error of a model that is down).</summary>
    /// <param name="embed">Answers one embed request.</param>
    /// <returns>The engine.</returns>
    public static FakeContextEngine WithEmbed(Func<EmbedRecordsRequest, Result<EmbedRecordsReport>> embed) => new(probes: null, embed);

    /// <summary>An engine like <see cref="Instance"/> whose upkeep pass answers with <paramref name="upkeep"/> (what it did, or an error).</summary>
    /// <param name="upkeep">Answers one pass.</param>
    /// <returns>The engine.</returns>
    public static FakeContextEngine WithUpkeep(Func<Result<StoreUpkeep?>> upkeep) => new(probes: null, embed: null, upkeep);

    /// <inheritdoc />
    public Result<ContextSettings> CheckSettings(JsonElement? section, IReadOnlyList<ProfileRepoEntry> repos) =>
        SettingsReader.Read(section).Bind(read => _scrubbers.For(read.ExtraPatterns)).Bind(_ => SettingsReader.Check(section, repos));   // the keys, then the patterns, then the repos

    /// <inheritdoc />
    public ValueTask<Result<ContextResult>> Query(ContextQuery query, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ContextResult>>(Down());

    /// <inheritdoc />
    public ValueTask<Result<SourcesView>> Sources(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SourcesView>>(Down());

    /// <inheritdoc />
    public ValueTask<Result<bool>> HasSyncGap(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<bool>>(Down());

    /// <inheritdoc />
    public ValueTask<Result<RefreshReport>> Refresh(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<RefreshReport>>(Down());

    /// <summary>No map: every map call answers SND-CONTEXT-030.</summary>
    public ValueTask<Result<SyncReport>> Sync(string? source, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SyncReport>>(Down());

    /// <summary>The fake keeps no records: a project read answers like every query (all sources unavailable).</summary>
    public ValueTask<Result<ProjectFactsAnswer>> Projects(ProjectFactsRequest request, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ProjectFactsAnswer>>(Down());

    /// <summary>The open pull requests <see cref="OpenPulls"/> returns; empty by default.</summary>
    public IReadOnlyList<StoredRecord> Pulls { get; set; } = [];

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyList<StoredRecord>>>(Pulls.Where(r => audience.Allows(r.Audience, r.Key)).ToList());

    /// <summary>The fake keeps no record store: no key has a stored pull request.</summary>
    public ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<StoredRecord>>([]));

    /// <summary>The fake keeps no library: every read finds nothing.</summary>
    public ValueTask<Result<IReadOnlyList<LibraryDoc>>> ListDocs(LibraryDocFilter filter, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<LibraryDoc>>([]));

    /// <summary>The fake keeps no library: no doc names any issue.</summary>
    public ValueTask<Result<IReadOnlyDictionary<string, IReadOnlyList<LibraryDoc>>>> DocsNaming(IReadOnlyList<string> issueKeys, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyDictionary<string, IReadOnlyList<LibraryDoc>>>(new Dictionary<string, IReadOnlyList<LibraryDoc>>(StringComparer.Ordinal)));

    /// <summary>The fake keeps no library: it returns no doc.</summary>
    public ValueTask<Result<LibraryDoc?>> GetDoc(RecordKey key, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<LibraryDoc?>>((LibraryDoc?)null);

    /// <summary>The fake keeps no library: it returns no items.</summary>
    public ValueTask<Result<IReadOnlyList<LibraryItem>>> Items(RecordKey docKey, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<LibraryItem>>([]));

    /// <summary>The fake keeps no library: every ref is missing.</summary>
    public ValueTask<Result<IReadOnlyList<LibraryRefResolution>>> Resolve(IReadOnlyList<string> refs, string? repo, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<LibraryRefResolution>>([.. refs.Select(static r => new LibraryRefResolution(r, LibraryRefStatus.Missing, Doc: null, Item: null))]));

    /// <summary>The fake keeps no library: it returns no claims.</summary>
    public ValueTask<Result<IReadOnlyList<LibraryClaim>>> Claims(RecordKey prKey, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<LibraryClaim>>([]));

    /// <summary>The fake keeps no library: it returns an empty map.</summary>
    public ValueTask<Result<IReadOnlyDictionary<RecordKey, IReadOnlyList<LibraryClaim>>>> Claims(IReadOnlyList<RecordKey> prKeys, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyDictionary<RecordKey, IReadOnlyList<LibraryClaim>>>(new Dictionary<RecordKey, IReadOnlyList<LibraryClaim>>()));

    /// <summary>The fake reads no library: no roots, unless <see cref="WithLibraryRoots"/> set them.</summary>
    public ValueTask<Result<IReadOnlyList<LibraryRootStatus>>> Roots(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_roots ?? Results.Success<IReadOnlyList<LibraryRootStatus>>([]));

    /// <summary>The fake keeps no library: it returns no claims.</summary>
    public ValueTask<Result<IReadOnlyList<LibraryClaim>>> ClaimsOn(RecordKey docKey, AudienceScope audience, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<LibraryClaim>>([]));

    /// <summary>The fake keeps no records: the Linear issue reads answer like every query (all sources unavailable).</summary>
    public ValueTask<Result<LinearIssuePage>> IssueList(LinearIssueFilter filter, LinearIssueCursor? after, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(LinearIssues is { } answer ? answer(filter, scope) : Down());

    /// <summary>Gets what <see cref="IssueList"/> answers; null keeps the unavailable answer.</summary>
    public Func<LinearIssueFilter, ContextScope, Result<LinearIssuePage>>? LinearIssues { get; private init; }

    /// <summary>Gets the workspace slug answered by <see cref="WorkspaceUrlKey"/>; null keeps the unavailable answer.</summary>
    public string? LinearWorkspace { get; private init; }

    /// <summary>An engine like <see cref="Instance"/> whose Linear issue reads answer with <paramref name="issues"/> and optional <paramref name="workspace"/>.</summary>
    public static FakeContextEngine WithLinearIssues(Func<LinearIssueFilter, ContextScope, Result<LinearIssuePage>> issues, string? workspace = null) =>
        new(probes: null) { LinearIssues = issues, LinearWorkspace = workspace };

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<LinearIssueDetail?>> IssueGet(LinearIssueKey key, ContextScope scope, CancellationToken cancellationToken)
    {
        if (LinearIssues is not { } answer)
        {
            return ValueTask.FromResult<Result<LinearIssueDetail?>>(Down());
        }

        var page = answer(new LinearIssueFilter(), scope);
        if (page.IsError)
        {
            return ValueTask.FromResult<Result<LinearIssueDetail?>>(page.Error);
        }

        var found = page.Value.Issues.FirstOrDefault(i => string.Equals(i.Fields.Identifier, key.ToString(), StringComparison.OrdinalIgnoreCase));
        return ValueTask.FromResult(Results.Success<LinearIssueDetail?>(found is null ? null : new LinearIssueDetail(found, Removed: false, Parent: null, [])));
    }

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<IReadOnlyList<LinearSubtask>>> IssueSubtasks(IReadOnlyList<string> identifiers, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Subtasks is { } answer ? answer(identifiers, scope) : Down());

    /// <summary>Gets what <see cref="IssueSubtasks"/> answers; null keeps the unavailable answer.</summary>
    public Func<IReadOnlyList<string>, ContextScope, Result<IReadOnlyList<LinearSubtask>>>? Subtasks { get; private init; }

    /// <summary>Gets the one feed row <see cref="Progress"/> answers; null keeps the unavailable answer.</summary>
    public SourceProgress? Feed { get; private init; }

    /// <summary>An engine like <see cref="Instance"/> whose sub-issue read answers with <paramref name="subtasks"/> and whose progress is <paramref name="feed"/>.</summary>
    public static FakeContextEngine WithSubtasks(Func<IReadOnlyList<string>, ContextScope, Result<IReadOnlyList<LinearSubtask>>> subtasks, SourceProgress feed) =>
        new(probes: null) { Subtasks = subtasks, Feed = feed };

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<LinearIssueCounts>> IssueCounts(LinearIssueFilter filter, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<LinearIssueCounts>>(Down());

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<LinearIssueRow?>> IssueGet(RecordKey key, ContextScope scope, CancellationToken cancellationToken)
    {
        if (LinearIssues is not { } answer)
        {
            return ValueTask.FromResult<Result<LinearIssueRow?>>(Down());
        }

        var page = answer(new LinearIssueFilter(), scope);
        if (page.IsError)
        {
            return ValueTask.FromResult<Result<LinearIssueRow?>>(page.Error);
        }

        return ValueTask.FromResult(Results.Success(page.Value.Issues.FirstOrDefault(i => i.Key == key)));
    }

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<IReadOnlyList<LinearCommentRow>>> IssueComments(RecordKey key, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyList<LinearCommentRow>>>(Down());

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<LinearTeamLookups?>> IssueLookups(string team, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Lookups is { } answer ? answer(team, scope) : Down());

    /// <summary>Gets what <see cref="IssueLookups"/> answers, given the team and the scope it was asked under; null keeps the unavailable answer.</summary>
    public Func<string, ContextScope, Result<LinearTeamLookups?>>? Lookups { get; private init; }

    /// <summary>An engine like <see cref="Instance"/> whose pickers' read answers with <paramref name="lookups"/>, so a test can refuse a scope as Context does.</summary>
    /// <param name="lookups">The answer, given the team and the scope.</param>
    /// <returns>The engine.</returns>
    public static FakeContextEngine WithLookups(Func<string, ContextScope, Result<LinearTeamLookups?>> lookups) => new(probes: null) { Lookups = lookups };

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<UserRef?>> LinearViewer(CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<UserRef?>>(Down());

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<IReadOnlyDictionary<ExternalId, string>>> ProjectTitles(IReadOnlyList<ExternalId> projects, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyDictionary<ExternalId, string>>>(Down());

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<string?>> WorkspaceUrlKey(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(LinearWorkspace is { } ws ? Results.Success<string?>(ws) : Down());

    /// <inheritdoc cref="IssueList"/>
    public ValueTask<Result<LinearSince>> IssueSince(DateTimeOffset marker, ExternalId viewer, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<LinearSince>>(Down());

    /// <summary>An embed run answers like every query (all sources unavailable) unless the engine came from <see cref="WithEmbed"/>.</summary>
    public ValueTask<Result<EmbedRecordsReport>> Embed(EmbedRecordsRequest request, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_embed is null ? (Result<EmbedRecordsReport>)Down() : _embed(request));

    /// <summary>The fake runs no feeds.</summary>
    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SyncReport>>(Down());

    /// <summary>The fake runs no feeds.</summary>
    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, SourceId source, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SyncReport>>(Down());

    /// <summary>The fake reads no records.</summary>
    public ValueTask<Result<DecisionReport>> Decide(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<DecisionReport>>(Down());

    /// <summary>The fake keeps no record store.</summary>
    public ValueTask<Result<IReadOnlyList<SourceProgress>>> Progress(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Feed is { } row ? Results.Success<IReadOnlyList<SourceProgress>>([row]) : Down());

    /// <summary>The fake keeps no record store.</summary>
    public ValueTask<Result<ConceptStatus>> ConceptStatus(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ConceptStatus>>(Down());

    public ValueTask<Result<SourceCounts>> Counts(SourceId source, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<SourceCounts>>(Down());

    /// <summary>The fake keeps no record store.</summary>
    public ValueTask<Result<int>> Purge(SourceId source, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<int>>(Down());

    public ValueTask<Result<MapFilePreview>> PreviewMap(string path, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapFilePreview>();

    /// <inheritdoc/>
    public ValueTask<Result<MapImported>> ImportMap(string path, string confirmedHash, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapImported>();

    /// <inheritdoc/>
    public ValueTask<Result<MapExported>> ExportMap(string? path, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapExported>();

    /// <inheritdoc/>
    public ValueTask<Result<MapStatusView>> MapStatus(string? anchor, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapStatusView>();

    /// <summary>With no probes a run answers SND-CONTEXT-036; with <see cref="WithProbes"/> it runs them.</summary>
    public async ValueTask<Result<ProbeRun>> EvalProbes(string? file, Func<ProbeCase, CancellationToken, ValueTask<Result<ContextResult>>> ask, CancellationToken cancellationToken)
    {
        if (_probes is null)
        {
            return ContextErrors.NoProbeFile.With("this test engine has no probe file");
        }

        var report = await ProbeRunner.Run(new ProbeFile(file ?? "/probes/probes.json", "fake-hash", _probes), ask, baseline: null, DateTimeOffset.UnixEpoch, cancellationToken).ConfigureAwait(false);
        return report.IsError ? report.Error : new ProbeRun(report.Value, Path: null);
    }

    /// <summary>The fake keeps no history or issues: a backtest finds no eligible sample (SND-CONTEXT-080).</summary>
    public ValueTask<Result<BacktestRun>> EvalBacktest(BacktestRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<BacktestRun>>(ContextErrors.NoEligibleSample.With("this test engine has no merge history or issues"));

    /// <summary>The fake has no map: SND-CONTEXT-030.</summary>
    public ValueTask<Result<MapQualityRun>> EvalMap(MapQualityRequest request, CancellationToken cancellationToken) => NoMap<MapQualityRun>();

    /// <summary>The fake keeps no eval files.</summary>
    public ValueTask<Result<EvalPurgeReport>> EvalPurge(EvalPurgeRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<EvalPurgeReport>>(new EvalPurgeReport(0, 0, 0));

    /// <inheritdoc/>
    public ValueTask<Result<NodeView>> ShowNode(string key, ContextScope scope, CancellationToken cancellationToken) => NoMap<NodeView>();

    /// <inheritdoc/>
    public ValueTask<Result<NeighborsView>> Neighbors(string key, int? depth, ContextScope scope, CancellationToken cancellationToken) => NoMap<NeighborsView>();

    /// <inheritdoc/>
    public ValueTask<Result<PathView>> Path(string from, string to, ContextScope scope, CancellationToken cancellationToken) => NoMap<PathView>();

    /// <inheritdoc/>
    public ValueTask<Result<MapBuildReport>> BuildMap(IProgress<string>? progress, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapBuildReport>();

    /// <inheritdoc/>
    public ValueTask<Result<ReviewQueueView>> ReviewQueue(int? limit, ContextScope scope, CancellationToken cancellationToken) => NoMap<ReviewQueueView>();

    /// <inheritdoc/>
    public ValueTask<Result<ReviewResult>> ApplyReview(ReviewDecision decision, ContextScope scope, CancellationToken cancellationToken) => NoMap<ReviewResult>();

    /// <inheritdoc/>
    public ValueTask<Result<ReviewExported>> ExportReview(string? path, ContextScope scope, CancellationToken cancellationToken) => NoMap<ReviewExported>();

    /// <inheritdoc/>
    public ValueTask<Result<ReviewResult>> ApplyReviewFile(string path, ContextScope scope, CancellationToken cancellationToken) => NoMap<ReviewResult>();

    /// <inheritdoc/>
    public ValueTask<Result<ReviewHistoryView>> ReviewHistory(int? limit, ContextScope scope, CancellationToken cancellationToken) => NoMap<ReviewHistoryView>();

    /// <inheritdoc/>
    public ValueTask<Result<ReviewFilePreview>> PreviewReviewFile(string path, ContextScope scope, CancellationToken cancellationToken) => NoMap<ReviewFilePreview>();

    /// <inheritdoc/>
    public ValueTask<Result<MapPromoted>> Promote(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => NoMap<MapPromoted>();

    /// <inheritdoc/>
    public ValueTask<Result<CleanupReport>> CleanDraft(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => NoMap<CleanupReport>();

    /// <inheritdoc/>
    public ValueTask<Result<ConceptScanReport>> ScanConcepts(ContextScope scope, CancellationToken cancellationToken, int? expectedVersion = null) => NoMap<ConceptScanReport>();

    /// <inheritdoc/>
    public ValueTask<Result<MapPublishState>> Held(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new MapPublishState(Hold: null, LatestDraft: null, Current: null, CurrentHeads: [])));   // no map, so nothing is held

    /// <inheritdoc/>
    public ValueTask<Result<MapHold>> Hold(MapHold hold, ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<MapHold>>(ContextErrors.DraftChanged.With("this test engine has no draft to hold"));

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Release(int version, ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));

    /// <inheritdoc/>
    public ValueTask<Result<MapPublishView>> PublishStatus(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new MapPublishView(Repos: [], Hold: null, LatestDraft: null, Current: null, CurrentHeads: [])));

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<PinMove>>> PinMoves(MapVersion from, MapVersion to, ContextScope scope, CancellationToken cancellationToken) => NoMap<IReadOnlyList<PinMove>>();

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<RepoHead>>> MapHeads(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyList<RepoHead>>>(Array.Empty<RepoHead>());

    /// <inheritdoc/>
    public ValueTask<Result<RelinkPinAliasesResult>> RelinkPinAliases(ContextScope scope, CancellationToken cancellationToken) =>
        NoMap<RelinkPinAliasesResult>();

    /// <inheritdoc/>
    public ValueTask<Result<ProposeResult>> Propose(ScopeProposal proposal, ContextScope scope, CancellationToken cancellationToken) =>
        proposal.Surfaces.Count == 0 ? ValueTask.FromResult(Results.Success(new ProposeResult(Draft: null, Added: 0, Existing: 0, Rejected: 0))) : NoMap<ProposeResult>();   // like the engine: with no map a withdrawal has nothing to take back

    /// <inheritdoc/>
    public ValueTask<Result<ProposalsView>> Proposals(string run, ContextScope scope, CancellationToken cancellationToken) => NoMap<ProposalsView>();

    /// <inheritdoc/>
    public ValueTask<Result<LensesView>> Lenses(string anchor, MapRead read, int? depth, ContextScope scope, CancellationToken cancellationToken) => NoMap<LensesView>();

    /// <inheritdoc/>
    public ValueTask<Result<LensesSetView>> LensesOf(IReadOnlyList<string> anchors, MapRead read, int? depth, ContextScope scope, CancellationToken cancellationToken) => NoMap<LensesSetView>();

    /// <inheritdoc/>
    public ValueTask<Result<SubgraphView>> Subgraph(SubgraphQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<SubgraphView>();

    /// <inheritdoc/>
    public ValueTask<Result<CodeView>> Code(IReadOnlyList<string> anchors, bool draft, string? mapVersion, ContextScope scope, CancellationToken cancellationToken) => NoMap<CodeView>();

    /// <inheritdoc/>
    public ValueTask<Result<HistoryView>> History(IReadOnlyList<string> anchors, HistoryWindow window, MapRead read, ContextScope scope, CancellationToken cancellationToken) => NoMap<HistoryView>();

    /// <inheritdoc/>
    public ValueTask<Result<LensesView>> Lenses(string anchor, MapRead read, LensRange range, ContextScope scope, CancellationToken cancellationToken) => NoMap<LensesView>();

    /// <inheritdoc/>
    public ValueTask<Result<LensesSetView>> LensesOf(IReadOnlyList<string> anchors, MapRead read, LensRange range, ContextScope scope, CancellationToken cancellationToken) => NoMap<LensesSetView>();

    /// <inheritdoc/>
    public ValueTask<Result<WholeMapView>> WholeMap(WholeMapQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<WholeMapView>();

    public ValueTask<Result<MapSearchView>> Search(MapSearchQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapSearchView>();

    public ValueTask<Result<FileMapView>> FileMap(FileMapQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<FileMapView>();

    /// <inheritdoc/>
    public ValueTask<Result<ConceptsView>> Concepts(ConceptsQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<ConceptsView>();

    /// <inheritdoc/>
    public ValueTask<Result<ConceptMembersView>> ConceptMembers(ConceptMembersQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<ConceptMembersView>();

    /// <inheritdoc/>
    public ValueTask<Result<ConceptGlossaryView>> ConceptGlossary(ConceptGlossaryQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<ConceptGlossaryView>();

    /// <inheritdoc/>
    public ValueTask<Result<PagesView>> Pages(PagesQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<PagesView>();

    /// <inheritdoc/>
    public ValueTask<Result<MapHealth>> CheckPages(ContextScope? scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new MapHealth("context:pages", MapHealthState.Ok, "no map yet", string.Empty)));

    /// <inheritdoc/>
    public ValueTask<Result<PinSuggestView>> PinSuggest(PinSuggestQuery query, ContextScope scope, CancellationToken cancellationToken) => NoMap<PinSuggestView>();

    /// <inheritdoc/>
    public ValueTask<Result<PageMapFacts>> PageFacts(ContextScope scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new PageMapFacts(MapVersion: null, new PageFacts(new HashSet<ConceptId>(), new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)), [])));

    /// <inheritdoc/>
    public ValueTask<Result<MapHealth>> CheckMap(ContextScope? scope, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new MapHealth("context:map", MapHealthState.Warn, "no map yet", "sindri context map import <file>")));

    /// <inheritdoc/>
    public ValueTask<Result<MapChecksView>> MapStructure(MapChecksSource source, IProgress<string>? progress, ContextScope scope, CancellationToken cancellationToken) => NoMap<MapChecksView>();

    /// <inheritdoc/>
    public ValueTask<Result<MapHealth>> CheckRetention(CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new MapHealth("context:retention", MapHealthState.Ok, "nothing to purge", Fix: null)));

    /// <inheritdoc/>
    public ValueTask<Result<MapHealth>> CheckStore(CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new MapHealth("context:store", MapHealthState.Ok, "no store yet", Fix: null)));

    /// <inheritdoc/>
    public ValueTask<Result<StoreUpkeep?>> Upkeep(CancellationToken cancellationToken) =>
        ValueTask.FromResult(_upkeep is null ? Results.Success<StoreUpkeep?>(value: null) : _upkeep());

    /// <inheritdoc/>
    public ValueTask<Result<PurgeReport>> PurgeExpired(CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(new PurgeReport(Exports: 0, Versions: 0)));

    private static ValueTask<Result<T>> NoMap<T>() => ValueTask.FromResult<Result<T>>(ContextErrors.NoMap.With("this test engine has no map"));

    private static Error Down() => ContextErrors.AllSourcesUnavailable.With("this test engine answers settings checks only");

    /// <summary>What <see cref="ScopeGraph"/> answers; SND-CONTEXT-153 unless a test sets a graph.</summary>
    public Result<ScopeGraphView> ScopeGraphAnswer { get; set; } = ContextErrors.ScopeGraphUnavailable.With("the fake builds no scoping graph");

    /// <summary>What <see cref="GraphReads"/> answers; SND-CONTEXT-153 unless a test sets the reads.</summary>
    public Result<IReadOnlyList<GraphRead>> GraphReadsAnswer { get; set; } = ContextErrors.ScopeGraphUnavailable.With("the fake keeps no graph call log");

    /// <summary>The graph queries asked, in order.</summary>
    public IList<ScopeGraphQuery> ScopeGraphQueries { get; } = [];

    /// <inheritdoc/>
    public ValueTask<Result<ScopeGraphView>> ScopeGraph(ScopeGraphQuery query, ContextScope scope, CancellationToken cancellationToken)
    {
        ScopeGraphQueries.Add(query);
        return ValueTask.FromResult(ScopeGraphAnswer);
    }

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<GraphRead>>> GraphReads(string instanceAddress, string runToken, CancellationToken cancellationToken) =>
        ValueTask.FromResult(GraphReadsAnswer);

    /// <summary>What <see cref="RememberScopeGraph"/> answers; success unless a test sets an error.</summary>
    public Result<bool> RememberAnswer { get; set; } = Results.Success(value: true);

    /// <summary>The graphs remembered, in order, by instance.</summary>
    public IList<(string Instance, ScopeGraphView Graph)> Remembered { get; } = [];

    /// <inheritdoc/>
    public ValueTask<Result<bool>> RememberScopeGraph(string instanceAddress, ScopeGraphView view, CancellationToken cancellationToken)
    {
        Remembered.Add((instanceAddress, view));
        return ValueTask.FromResult(RememberAnswer);
    }

    /// <inheritdoc/>
    public ValueTask<Result<GraphRead>> ReadInScopeGraph(string instanceAddress, string runToken, GraphRead read, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The fake checks no scoped reads");
}
