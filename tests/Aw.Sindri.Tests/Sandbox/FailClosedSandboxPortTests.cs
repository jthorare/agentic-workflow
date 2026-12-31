using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;

namespace Aw.Sindri.Tests.Sandbox;

[Lane(TestLane.Unit)]
public sealed class FailClosedSandboxPortTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unreadable_ledger_fails_closed_and_never_reads_views(bool failedScan)
    {
        var slice = new SliceHarness();
        var ct = TestContext.Current.CancellationToken;
        var grant = await slice.HoldLease();
        var malformed = slice.Events.Entry(EventTypes.ItemCreated, new SandboxLearnEnded(slice.Clock.GetUtcNow(), null), "bad-item");
        Assert.True((await slice.Store.Append(malformed, grant, ct)).IsSuccess);
        var ledger = new SwitchableLedgerReader(slice.Store) { Failing = failedScan };

        var history = await new LedgerLearnHistory(ledger, slice.Events).Read("web", ct);
        var owners = await new LedgerLaunchOwners(ledger, slice.Events).Read(ct);

        Assert.Equal(int.MaxValue, history.LearnRuns);
        Assert.Empty(owners);
    }
}
