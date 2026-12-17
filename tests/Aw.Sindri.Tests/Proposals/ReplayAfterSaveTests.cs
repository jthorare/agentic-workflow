using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Evolve;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Tests.Evolve;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Proposals;

/// <summary>
/// ReplayAfterSave (issue 5222, plan position 09, TP-30): a pass that crashes after saving but before moving the cursor replays its page on the next pass
/// without duplicating the proposal or its sources, and never brings back a proposal the owner rejected.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ReplayAfterSaveTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly LedgerDatabase _database;
    private readonly SqliteProposalStore _store;
    private readonly FakeCorrectionLog _log = new(Corrections.Fix(1, "aa01"), Corrections.Fix(2, "bb02", provider: "codex"));

    public ReplayAfterSaveTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), _clock);
        _store = new SqliteProposalStore(_database, new SequentialIdGenerator(), _clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    [Fact]
    public async Task A_crash_before_the_cursor_moves_replays_into_the_same_proposal_with_the_same_sources()
    {
        var cursor = new CrashingCursor(crashes: 1);

        var crashed = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        var cursorAfterCrash = cursor.Position;
        var afterCrash = Assert.Single((await _store.List(state: null, Token)).Value);
        var replayed = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        var afterReplay = Assert.Single((await _store.List(state: null, Token)).Value);

        Assert.True(crashed.IsError);
        Assert.Equal(0, cursorAfterCrash);
        Assert.Equal(0, replayed.Value.Nominated);   // why: the crashed pass saved it; the replay merges into it and counts no new nomination
        Assert.Equal(1, replayed.Value.Merged);
        Assert.Equal(2, replayed.Value.Cursor);
        Assert.Equal(2, cursor.Position);
        Assert.Equal(afterCrash.Id, afterReplay.Id);
        Assert.Equal(afterCrash.Sessions, afterReplay.Sessions);
        Assert.Equal(afterCrash.Original.Evidence, afterReplay.Original.Evidence);
        Assert.Equal(CorrectionIngest.Origin, afterReplay.Origin);
    }

    [Fact]
    public async Task A_replay_after_the_owner_rejected_the_proposal_leaves_it_rejected_and_writes_nothing()
    {
        var cursor = new CrashingCursor(crashes: 1);
        _ = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        var saved = Assert.Single((await _store.List(state: null, Token)).Value);
        _ = await _store.Reject(saved.Id, Token);

        var replayed = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        var after = Assert.Single((await _store.List(state: null, Token)).Value);

        Assert.Equal(0, replayed.Value.Nominated);
        Assert.Equal(1, replayed.Value.PreviouslyRejected);
        Assert.Equal(ProposalState.Rejected, after.State);
        Assert.Equal(saved.UpdatedAt, after.UpdatedAt);
        Assert.Equal(2, cursor.Position);
    }

    [Fact]
    public async Task Two_independent_fixes_in_two_passes_nominate_on_the_second_pass()
    {
        var log = new FakeCorrectionLog(Corrections.Fix(1, "aa01"));
        var cursor = new CrashingCursor(crashes: 0);

        var monday = await new CorrectionIngest(_store, cursor, log).Run(Token);
        log.Rows.Add(Corrections.Fix(2, "bb02", provider: "codex"));
        var thursday = await new CorrectionIngest(_store, cursor, log).Run(Token);

        Assert.Equal((0, 1L), (monday.Value.Nominated, monday.Value.Cursor));
        Assert.Equal((1, 2L), (thursday.Value.Nominated, thursday.Value.Cursor));
        Assert.Equal(["transcript:aa010000#1", "transcript:bb020000#2"], Assert.Single((await _store.List(state: null, Token)).Value).Original.Evidence);
    }

    [Fact]
    public async Task A_pass_after_a_clean_pass_reads_nothing_new_and_saves_nothing()
    {
        var cursor = new CrashingCursor(crashes: 0);
        _ = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        var before = Assert.Single((await _store.List(state: null, Token)).Value);

        var again = await new CorrectionIngest(_store, cursor, _log).Run(Token);

        Assert.Equal(new CorrectionIngested(0, 0, 0, 0, 0, 2), again.Value);
        Assert.Equal(before.UpdatedAt, Assert.Single((await _store.List(state: null, Token)).Value).UpdatedAt);
    }

    [Fact]
    public async Task A_contradiction_after_nomination_parks_the_live_proposal_so_it_can_never_be_staged()
    {
        var cursor = new CrashingCursor(crashes: 0);
        _ = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        _log.Rows.Add(Corrections.Of(3, CorrectionDisposition.FalsePositive, "cc03"));

        var contested = await new CorrectionIngest(_store, cursor, _log).Run(Token);
        var parked = Assert.Single((await _store.List(state: null, Token)).Value);

        Assert.Equal(1, contested.Value.Contested);
        Assert.Equal(ProposalState.Held, parked.State);
        Assert.False(ProposalStates.CanStage(parked.State, parked.Attempts));
        Assert.True(parked.Rejectable);   // the owner still decides
    }

    [Fact]
    public async Task Hold_leaves_a_rejected_proposal_alone_and_finds_nothing_for_an_unknown_title()
    {
        _ = await new CorrectionIngest(_store, new CrashingCursor(crashes: 0), _log).Run(Token);
        var saved = Assert.Single((await _store.List(state: null, Token)).Value);
        _ = await _store.Reject(saved.Id, Token);

        var rejected = await _store.Hold(Corrections.Target, "run the tests, before saying DONE!", Token);
        var unknown = await _store.Hold(Corrections.Target, "Some other correction", Token);

        Assert.Null(rejected.Value);
        Assert.Null(unknown.Value);
        Assert.Equal(ProposalState.Rejected, Assert.Single((await _store.List(state: null, Token)).Value).State);
    }

    [Fact]
    public async Task The_saved_proposal_holds_only_opaque_refs_and_needs_approval()
    {
        var result = await new CorrectionIngest(_store, new CrashingCursor(crashes: 0), _log).Run(Token);
        var saved = Assert.Single((await _store.List(state: null, Token)).Value);

        Assert.Equal(1, result.Value.Nominated);
        Assert.Equal(["transcript:aa010000#1", "transcript:bb020000#2"], saved.Original.Evidence);
        Assert.Equal(["transcript:aa010000", "transcript:bb020000"], saved.Sessions);
        Assert.Equal(ProposalTier.Approval, saved.Tier);   // why: a mined correction names no file yet, so the tier fails closed
    }

    // why: a cursor whose first writes fail the way a crash between the save and the cursor write leaves things
    private sealed class CrashingCursor(int crashes) : ICorrectionCursor
    {
        private int _crashes = crashes;

        public long Position { get; private set; }

        public ValueTask<Result<long>> Read(CancellationToken cancellationToken) => ValueTask.FromResult<Result<long>>(Position);

        public ValueTask<Result<Unit>> Advance(long sequence, CancellationToken cancellationToken)
        {
            if (_crashes > 0)
            {
                _crashes--;
                return ValueTask.FromResult<Result<Unit>>(SindriErrors.InvalidInput.With("crash before the cursor write"));
            }

            Position = sequence;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }
}
