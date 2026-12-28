using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>An append that waits out a pause of the writes (issue 7057): what the 'notify' and 'ask_owner' steps write.</summary>
public sealed class PausedAppendTests
{
    private readonly SliceHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task An_append_in_a_pause_waits_and_is_written_once_under_the_new_epoch()
    {
        var old = await _h.HoldLease();
        Assert.True(_h.Held.PauseWrites(old, _h.Clock.GetUtcNow()));

        var waiting = Append(busyTries: 1);
        var waited = !waiting.IsCompleted;
        _ = _h.Held.ResumeWrites((await _h.Store.Reclaim(old, Token)).Value, _h.Clock.GetUtcNow());

        Assert.True(waited);
        Assert.True((await waiting.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token)).IsSuccess);
        Assert.Equal(old.Epoch + 1, Assert.Single(_h.Store.Events).Epoch);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_locked_ledger_is_asked_again_and_then_its_error_is_the_answer()
    {
        _ = await _h.HoldLease();
        var ledger = new AppendFailingLedger(_h.Store);

        var refused = await PausedAppend.Append(ledger, _h.Held, Entry(), busyTries: 3, Token);

        Assert.Equal(SindriErrors.LedgerUnavailable.Code, refused.Error.Code);
        Assert.Equal(3, ledger.Appends);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_lease_and_without_a_pause_it_is_refused_at_once() =>
        Assert.Equal(SindriErrors.NotRunning.Code, (await Append(busyTries: 3)).Error.Code);

    private Task<Result<LedgerAppend>> Append(int busyTries) => PausedAppend.Append(_h.Store, _h.Held, Entry(), busyTries, Token).AsTask();

    private LedgerEntry Entry() => _h.Events.Entry(EventTypes.ProcessStopped, new ProcessStopped(1, 1, StopReason.Signal), "one");
}
