using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Wall;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>A pane for a session outside tmux and Rex names where it runs and says why it has no output (issue 6531).</summary>
[Lane(TestLane.Unit)]
public sealed class LiveWallNoOutputPaneTests
{
    private static WallPaneCardViewModel Pane(string kind, string label) =>
        new(
            new SessionRowView(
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
                new SessionHostView(kind, label, SocketKind: null, AttachedClients: null, Terminal: null, Session: null, Pane: null, Socket: null),
                Lane: null,
                LaunchId: null,
                StartedAt: A.Noon,
                Since: A.Noon,
                new SessionFocusView("none", Possible: false, Why: null),
                Title: "one",
                Pid: 2000),
            slotNumber: 1,
            new FakeTimeProvider(A.Noon),
            isMac: true,
            connector: null,
            (_, _) => Task.FromResult<string?>(null));

    [Fact]
    public void The_badge_names_the_host_and_not_tmux()
    {
        using var pane = Pane("warp", "Warp");

        Assert.Equal("Warp", pane.SourceBadge);
    }

    [Fact]
    public void The_body_says_the_output_cant_be_shown_and_what_would_show_it()
    {
        using var pane = Pane("warp", "Warp");

        Assert.Equal(
            "Warp: Sindri can't show this session's output. It shows sessions that run in tmux or Rex, so start the agent in one of those to watch it here.",
            pane.Terminal.CardBody);
    }
}
