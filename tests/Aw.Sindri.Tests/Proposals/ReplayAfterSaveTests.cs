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
    private readonly CorrectionOutcome[] _page = [Corrections.Fix(1, "aa01"), Corrections.Fix(2, "bb02", provider: "codex")];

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

        var crashed = await new CorrectionIngest(_store, cursor).Run(_page, Token);
        var cursorAfterCrash = cursor.Position;
        var afterCrash = Assert.Single((await _store.List(state: null, Token)).Value);
        var replayed = await new CorrectionIngest(_store, cursor).Run(_page, Token);
        var afterReplay = Assert.Single((await _store.List(state: null, Token)).Value);

        Assert.True(crashed.IsError);
        Assert.Equal(0, cursorAfterCrash);
        Assert.Equal(1, replayed.Value.Nominated);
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
        _ = await new CorrectionIngest(_store, cursor).Run(_page, Token);
        var saved = Assert.Single((await _store.List(state: null, Token)).Value);
        _ = await _store.Reject(saved.Id, Token);

        var replayed = await new CorrectionIngest(_store, cursor).Run(_page, Token);
        var after = Assert.Single((await _store.List(state: null, Token)).Value);

        Assert.Equal(0, replayed.Value.Nominated);
        Assert.Equal(1, replayed.Value.PreviouslyRejected);
        Assert.Equal(ProposalState.Rejected, after.State);
        Assert.Equal(saved.UpdatedAt, after.UpdatedAt);
        Assert.Equal(2, cursor.Position);
    }

    [Fact]
    public async Task The_saved_proposal_holds_only_opaque_refs_and_needs_approval()
    {
        var result = await new CorrectionIngest(_store, new CrashingCursor(crashes: 0)).Run(_page, Token);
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
