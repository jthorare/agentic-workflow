using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Node;

/// <summary>A node panel that could not read its node offers Retry (#3060): the same node is read again, and the button is not there while a read is in flight.</summary>
[Lane(TestLane.Unit)]
public sealed class NodePanelRetryTests
{
    private const string Node = "feature:tabs.tab-manager";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Result<NodeView>? Failed() => Results.Failure<NodeView>(new Error("SND-CONTEXT-001", ErrorKind.Unavailable, "x"));

    [Fact]
    public async Task Failed_panel_retry_reads_the_same_node_again()
    {
        List<string> reads = [];
        var panel = new NodePanelViewModel(_ => null, _ => { })
        {
            Loader = (key, _) =>
            {
                reads.Add(key);
                return Task.FromResult(Failed());
            },
        };
        await panel.Open(Node, Token);
        Assert.True(panel.IsFailed);
        Assert.True(panel.CanRetry);

        await panel.Retry(Token);

        Assert.Equal([Node, Node], reads);
        Assert.Equal(Node, panel.Key);
    }

    [Fact]
    public async Task Retry_hidden_while_loading()
    {
        var gate = new TaskCompletionSource<Result<NodeView>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var panel = new NodePanelViewModel(_ => null, _ => { }) { Loader = (_, _) => gate.Task };

        var opening = panel.Open(Node, Token);

        Assert.True(panel.IsLoading);
        Assert.False(panel.CanRetry);
        gate.SetResult(Failed());
        await opening;
        Assert.True(panel.CanRetry);
    }
}
