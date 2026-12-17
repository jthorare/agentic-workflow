using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Audience;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Records;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;
using Aw.Sindri.Tests.Workflow.Blocks.Input;
using RecordKey = Aw.Context.Core.Sources.RecordKey;
using SyncAttempt = Aw.Context.Core.Records.SyncAttempt;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// <see cref="ContextOpenPrIndex"/> under the real 'board-pr-sweep' service, over a record store seeded the way a sync leaves it (PR #4982 review round 1): a bound worktree turns
/// reclaimable only on a stored PR record in state Closed or Merged. No record is "not known" and keeps the worktree: a PR opened since the last sync (a), an open PR older than the
/// index window, which is never stored (c), and a PR of a listed repo with no profile repo, whose records the feed drops (d). A source whose last pull failed closes nothing (b),
/// though its phase still says Incremental, and so does a source that has no full read yet.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ContextOpenPrIndexTests
{
    private const string Context = """{"sources":{"github":{"repos":["Acme/api","acme/lib"]}}}""";

    private readonly ViewsHarness _v = new();
    private readonly FakeRecordStore _store = new();
    private LeaseGrant? _grant;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ContextOpenPrIndex Index() => new(_v.Slice.Profiles, EngineProxy.Of(new StoreContext(_store)));

    // The profile names one repo, 'api'; 'acme/lib' is listed for the GitHub source with no profile repo of that name.
    private async Task Approve()
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("api", "/repos/api")], Context: JsonDocument.Parse(Context).RootElement.Clone())).Value;
        _ = await _v.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Ct);
    }

    private static RecordWrite Pull(int number, RecordState state) =>
        RecordSamples.Write(RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"github:pr/Acme/api/{number}"), source: RecordSamples.Github) with
        {
            Kind = RecordKind.Pr,
            State = state,
            Audience = AudienceKey.From("repo:Acme/api"),
        }, "body");

    // One committed page of the GitHub source that leaves it in 'phase', as a sync tick does.
    private async Task Synced(SyncPhase phase, params RecordWrite[] pulls) =>
        Assert.True((await _store.Commit(new RecordBatch(RecordSamples.Github, pulls, [], new SyncPosition(SourceCursor.From("1"), phase, BackfillCursor: null), RecordSamples.Now), Ct)).IsSuccess);

    private Task Track(string id, string pr) =>
        _v.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(A.Worktree(id), "acme/api", "/w/" + id, "feat/" + id, Session: null, Card: null, pr));

    [Fact]
    public async Task A_stored_closed_record_and_a_stored_merged_record_each_make_the_bound_worktree_reclaimable()
    {
        await Approve();
        await Synced(SyncPhase.Incremental, Pull(7, RecordState.Closed), Pull(8, RecordState.Merged), Pull(9, RecordState.Open), Pull(10, RecordState.Draft));
        await Track("closed", "acme/api#7");
        await Track("merged", "acme/api#8");
        await Track("open", "acme/api#9");
        await Track("draft", "acme/api#10");

        await Tick();

        var closed = await Closed();
        (string, bool?)[] expected = [("acme/api#7", false), ("acme/api#8", true)];
        Assert.Equal(expected, closed.Select(static c => (c.Pr, c.Merged)));
        Assert.Equal(["closed", "merged"], await Reclaimable(), StringComparer.Ordinal);
    }

    /// <summary>Case (a): the PR opened after the last index sync, so the store has no record of it yet.</summary>
    [Fact]
    public async Task A_pr_opened_since_the_last_sync_has_no_record_and_keeps_its_worktree()
    {
        await Approve();
        await Synced(SyncPhase.Incremental, Pull(7, RecordState.Open));
        await Track("fresh", "acme/api#50");

        await Tick();

        Assert.Empty(await Closed());
        Assert.Empty(await Reclaimable());
        Assert.Empty((await Index().Closed(["acme/api#50"], Ct)).Value!);   // the source is trusted (not null); the PR is just not known
    }

    /// <summary>Case (b): the token expired after the source reached Incremental. The failed pull committed nothing, so the phase still says a full read is done and the stored Closed record may be stale.</summary>
    [Fact]
    public async Task A_source_whose_last_pull_failed_closes_nothing_though_its_phase_still_says_incremental()
    {
        await Approve();
        await Synced(SyncPhase.Incremental, Pull(7, RecordState.Closed));
        _ = await _store.RecordAttempt(RecordSamples.Github, new SyncAttempt(RecordSamples.Now, Failed: true, "401 from GitHub"), Ct);
        _ = await _store.RecordOutcome(RecordSamples.Github, new SyncOutcome(RecordSamples.Now, "SND-CONTEXT-010"), Ct);
        await Track("bound", "acme/api#7");
        await Track("fresh", "acme/api#50");

        await Tick();

        Assert.Null((await Index().Closed(["acme/api#7", "acme/api#50"], Ct)).Value);
        Assert.Empty(await Closed());
        Assert.Empty(await Reclaimable());
    }

    /// <summary>Case (b), each signal alone: a failure count with no stored error code, and an error code with no failure count.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_failure_count_alone_or_a_last_error_alone_marks_the_source_as_down(bool attempt, bool outcome)
    {
        await Approve();
        await Synced(SyncPhase.Incremental, Pull(7, RecordState.Closed));
        if (attempt)
        {
            _ = await _store.RecordAttempt(RecordSamples.Github, new SyncAttempt(RecordSamples.Now, Failed: true, "401 from GitHub"), Ct);
        }

        if (outcome)
        {
            _ = await _store.RecordOutcome(RecordSamples.Github, new SyncOutcome(RecordSamples.Now, "SND-CONTEXT-010"), Ct);
        }

        Assert.Null((await Index().Closed(["acme/api#7"], Ct)).Value);
    }

    [Theory]
    [InlineData(SyncPhase.Recent)]
    [InlineData(SyncPhase.Backfill)]
    public async Task A_source_with_no_full_read_yet_closes_nothing(SyncPhase phase)
    {
        await Approve();
        await Synced(phase, Pull(7, RecordState.Closed));
        await Track("bound", "acme/api#7");

        await Tick();

        Assert.Null((await Index().Closed(["acme/api#7"], Ct)).Value);
        Assert.Empty(await Reclaimable());
    }

    /// <summary>Case (c): an open PR with no update inside the index window is never stored, on any tick.</summary>
    [Fact]
    public async Task An_open_pr_older_than_the_index_window_is_never_stored_and_keeps_its_worktree_on_every_pass()
    {
        await Approve();
        await Synced(SyncPhase.Incremental);
        await Track("old", "acme/api#3");

        await Tick();
        await Tick();

        Assert.Empty(await Closed());
        Assert.Empty(await Reclaimable());
    }

    /// <summary>Case (d): 'acme/lib' is in 'context.sources.github.repos' with no profile repo of that name, so the feed stores none of its PRs. The listed repo with a profile repo still closes.</summary>
    [Fact]
    public async Task A_pr_of_a_listed_repo_with_no_profile_repo_has_no_record_and_keeps_its_worktree()
    {
        await Approve();
        await Synced(SyncPhase.Incremental, Pull(7, RecordState.Closed));
        await Track("lib", "acme/lib#9");
        await Track("unlisted", "someone/else#1");
        await Track("api", "acme/api#7");

        await Tick();

        Assert.Equal(["acme/api#7"], (await Closed()).Select(static c => c.Pr), StringComparer.Ordinal);
        Assert.Equal(["api"], await Reclaimable(), StringComparer.Ordinal);
    }

    /// <summary>A record the human's audiences don't cover is not read, so it can't close anything; a removed record (a tombstone) is not a close either.</summary>
    [Fact]
    public async Task A_closed_record_outside_the_owners_audiences_and_a_removed_record_close_nothing()
    {
        await Approve();
        var hidden = Pull(7, RecordState.Closed);
        await Synced(SyncPhase.Incremental, hidden with { Record = hidden.Record with { Audience = AudienceKey.From("repo:other/secret") } }, Pull(8, RecordState.Closed));
        Assert.True((await _store.Commit(new RecordBatch(RecordSamples.Github, [], [RecordKey.From("github:pr/Acme/api/8")], Position: null, RecordSamples.Now), Ct)).IsSuccess);

        Assert.Empty((await Index().Closed(["acme/api#7", "acme/api#8"], Ct)).Value!);
    }

    private async Task Tick()
    {
        _grant ??= await _v.Slice.HoldLease();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        var before = (await Closed()).Count;
        var result = await new BoardPrSweepService(_v.Views, Index(), _v.Slice.Store, _v.Slice.Events, BoardSweepParts.NoReverts(Index(), _v.Views), BoardSweepParts.NoHandsOff(_v.Views)).Run(new ScheduledRun(_grant, _v.Slice.Clock.GetUtcNow()), Ct);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        foreach (var closed in (await Closed()).Skip(before))
        {
            await _v.Fold(EventTypes.BoardPrClosed, closed);
        }
    }

    private async Task<IReadOnlyList<BoardPrClosed>> Closed() =>
        [.. (await _v.Slice.Store.ReadAfter(0, 1000, Ct)).Value.Where(static e => e.Envelope.Type == EventTypes.BoardPrClosed).Select(e => _v.Slice.Events.Payload<BoardPrClosed>(e).Value)];

    private async Task<string[]> Reclaimable() =>
        [.. (await _v.Views.Where<WorktreeRow>(ViewNames.Worktrees, ViewColumn.Reclaimable, "1", Ct)).Value.Select(static w => w.Path["/w/".Length..]).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Context's two reads the index makes, answered from a record store the way the engine answers them: <c language="text">StoredPulls</c> as ContextReads does (one Get per key),
    /// <c language="text">Progress</c> as IndexSync.ProgressRow does (the stored phase, the last outcome's code and the persisted failure count). Every other call goes to the fake engine.
    /// </summary>
    private sealed class StoreContext(FakeRecordStore store) : IContextPulls, IIndexSync
    {
        public ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken) =>
            throw new NotSupportedException("the sweep must not read the open list: a PR missing from it is not a closed PR");

        public async ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken)
        {
            var pulls = new List<StoredRecord>();
            foreach (var key in keys)
            {
                if ((await store.Get(key, cancellationToken)).Value is { Kind: RecordKind.Pr, RemovedAt: null } pull && audience.Allows(pull.Audience, pull.Key))
                {
                    pulls.Add(pull);
                }
            }

            return pulls;
        }

        public async ValueTask<Result<IReadOnlyList<SourceProgress>>> Progress(ContextScope scope, CancellationToken cancellationToken)
        {
            var position = await store.Position(RecordSamples.Github, cancellationToken);
            var last = (await store.LastOutcome(RecordSamples.Github, cancellationToken)).Value;
            var backoff = (await store.Backoff(RecordSamples.Github, cancellationToken)).Value;
            return new[]
            {
                SourceProgress.From(RecordSamples.Github, position.Value.Phase, last?.At, last?.Code) with { LastError = last?.Code, Failures = backoff.Failures, NextTry = backoff.NextTry },
            };
        }

        public ValueTask<Result<SyncReport>> Tick(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<SyncReport>> Tick(ContextScope scope, SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<DecisionReport>> Decide(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ConceptStatus>> ConceptStatus(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<SourceCounts>> Counts(SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<int>> Purge(SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
