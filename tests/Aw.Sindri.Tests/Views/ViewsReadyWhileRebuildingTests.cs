using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;

namespace Aw.Sindri.Tests.Views;

/// <summary>Why a command got 503 right after start (#5771): a rebuild publishes its cursor before it finishes, so reaching a sequence doesn't mean a command may run.</summary>
[Lane(TestLane.Unit)]
public sealed class ViewsReadyWhileRebuildingTests
{
    private readonly SliceHarness _h = new();

    [Fact]
    public async Task A_cursor_that_reached_the_sequence_in_a_rebuild_still_refuses_a_command()
    {
        var ct = TestContext.Current.CancellationToken;
        var progress = new ProjectorProgress(_h.Clock);
        progress.Publish(new ViewsStatus(Cursor: 3, LedgerHead: 3, ProjectedAt: null, Rebuilding: true, Stalled: false, StalledAt: null, StalledType: null));

        var reached = await progress.WaitFor(3, TimeSpan.FromSeconds(5), ct);
        var ready = await ViewsReady.Wait(progress, _h.Store, "the command wasn't run", ct);

        Assert.True(reached.IsSuccess);
        Assert.Equal(SindriErrors.ViewsRebuilding.Code, ready.Error.Code);
    }
}
