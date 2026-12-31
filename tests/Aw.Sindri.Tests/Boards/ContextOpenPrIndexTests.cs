using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Records;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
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
    private async Task Approve(string context = Context)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("api", "/repos/api")], Context: JsonDocument.Parse(context).RootElement.Clone())).Value;
        _ = await _v.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Ct);
    }

    private static RecordWrite Pull(int number, RecordState state, string? headSha = null) =>
        RecordSamples.Write(RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"github:pr/Acme/api/{number}"), source: RecordSamples.Github) with
        {
            Kind = RecordKind.Pr,
            State = state,
            Audience = AudienceKey.From("repo:Acme/api"),
            Pull = headSha is null ? null : new PullFacts([], headSha, []),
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

    [Fact]
    public async Task Closed_returns_the_stored_head_sha_only_for_merged_records()
    {
        await Approve();
        var mergedSha = new string('a', 40);
        await Synced(SyncPhase.Incremental, Pull(7, RecordState.Closed, new string('b', 40)), Pull(8, RecordState.Merged, mergedSha));

        var read = (await Index().Closed(["acme/api#7", "acme/api#8"], Ct)).Value!;

        Assert.Equal(new ClosedPull(Merged: false, HeadSha: null), read["acme/api#7"]);
        Assert.Equal(new ClosedPull(Merged: true, HeadSha: mergedSha), read["acme/api#8"]);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("invalid-profile")]
    [InlineData("invalid-context")]
    public async Task No_profile_an_invalid_profile_or_invalid_context_settings_leave_the_revert_watch_and_sweep_quiet(string kind)
    {
        if (string.Equals(kind, "invalid-profile", StringComparison.Ordinal))
        {
            _v.Slice.Profiles.Live = SindriErrors.ProfileInvalid.With("bad profile");
        }
        else if (string.Equals(kind, "invalid-context", StringComparison.Ordinal))
        {
            await Approve("""{"sources":{"github":{"repos":["not-a-repo"]}}}""");
        }

        var index = Index();
        var open = await index.Open(Ct);
        Assert.True(open.IsSuccess, open.IsError ? open.Error.Message : null);
        Assert.Null(open.Value);

        // why: the index returns null and history is empty, so the watch never calls the card writer
        var reverts = new BoardRevertWatch(index, index, null!, _v.Views);
        var service = new BoardPrSweepService(_v.Views, index, _v.Slice.Store, _v.Slice.Events, reverts, _v.Watch(index), BoardSweepParts.NoHandsOff(_v.Views));
        _grant ??= await _v.Slice.HoldLease();
        var result = await service.Run(new ScheduledRun(_grant, _v.Slice.Clock.GetUtcNow()), Ct);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.True(result.Value.Idle);
    }

    private async Task Tick()
    {
        _grant ??= await _v.Slice.HoldLease();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        var before = (await Closed()).Count;
        var service = new BoardPrSweepService(_v.Views, Index(), _v.Slice.Store, _v.Slice.Events, BoardSweepParts.NoReverts(Index(), _v.Views), _v.Watch(Index()), BoardSweepParts.NoHandsOff(_v.Views));
        var result = await service.Run(new ScheduledRun(_grant, _v.Slice.Clock.GetUtcNow()), Ct);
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
}
