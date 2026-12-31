using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Mate;

namespace Aw.Sindri.Ui.Tests.Mate;

/// <summary>The Mate's terminal has the size of its drawer (#7056): a pane says its size only when it changes, so each new socket gets the last one.</summary>
[Lane(TestLane.Unit)]
public sealed class MateDrawerFitTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly InlineUiContext _ui = new();

    public void Dispose() => _ui.Dispose();

    private static async Task Eventually(Func<bool> condition, string what)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), what);
    }

    [Fact]
    public async Task Opening_the_drawer_again_gives_the_new_socket_the_panes_size()
    {
        var server = new FakeSindriApi { MateStatus = new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux attach") };
        var connector = new FakeTerminalConnector { Script = ["""{"t":"ready","v":1}"""], StaysOpen = true };
        var drawer = new MateDrawerViewModel(server, static () => _url, connector);
        drawer.Open();
        await Eventually(() => connector.Opens.Count == 1, "the drawer never opened a socket");
        await drawer.Fit(90, 30);
        await Eventually(() => connector.Sent.Count == 1, "the first socket never got the size");
        drawer.Close();

        drawer.Open();   // the pane has the same size as before, so it reports none

        await Eventually(() => connector.Opens.Count == 2 && connector.Sent.Count == 2, "the second socket never got the pane's size");
        Assert.Equal(TerminalSocketMessages.Size(90, 30), connector.Sent[1]);
        drawer.Close();
    }
}
