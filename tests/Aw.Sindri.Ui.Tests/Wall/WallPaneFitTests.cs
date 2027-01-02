using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Wall;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>A Wall pane's terminal has the size of its pane (#7056): the size said before the socket opens reaches it.</summary>
[Lane(TestLane.Unit)]
public sealed class WallPaneFitTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static SessionRowView Row => new(
        "claude-code/s1",
        "claude-code",
        "Claude Code",
        "s1",
        IdKnown: true,
        "running",
        Asking: null,
        StateSource: "hook",
        Estimated: false,
        Repo: "agentic-workflow",
        Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: "sindri", AttachedClients: 1, Terminal: null, Session: "s1", Pane: "%1", Socket: null),
        Lane: null,
        LaunchId: null,
        StartedAt: A.Noon,
        Since: A.Noon,
        new SessionFocusView("none", Possible: false, Why: null),
        Title: "one",
        Pid: 2000);

    [Fact]
    public async Task A_size_said_before_the_pane_connects_reaches_its_new_socket()
    {
        var connector = new FakeTerminalConnector { Script = ["""{"t":"ready","v":1}"""], StaysOpen = true };
        using var pane = new WallPaneCardViewModel(Row, slotNumber: 1, new FakeTimeProvider(A.Noon), isMac: true, connector, static (_, _) => Task.FromResult<string?>(null));

        Assert.False(await pane.Fit(70, 20));   // no socket yet
        Assert.Empty(connector.Opens);
        pane.Connect(_url);

        for (var i = 0; i < 400 && connector.Sent.Count < 2; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        _ = Assert.Single(connector.Opens);
        // a pane that no view shows yet also says that it is hidden
        Assert.Equal([TerminalSocketMessages.Size(70, 20), TerminalSocketMessages.Attention(TerminalAttention.Hidden)], connector.Sent);
    }
}
