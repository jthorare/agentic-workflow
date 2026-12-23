using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The phone's Live Wall: one pane at a time, and only that pane has a terminal open.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneWallTests
{
    private readonly List<FakeTerminal> _opened = [];
    private readonly List<SessionRowView> _sessions = [];
    private Error? _refused;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private PhoneWallViewModel Wall() => new(
        _ => Task.FromResult<Result<SessionList>>(_refused is { } no ? no : new SessionList([.. _sessions], [], [])),
        target =>
        {
            var terminal = new FakeTerminal(target.Id);
            _opened.Add(terminal);
            return terminal;
        });

    private IEnumerable<string> Streaming => _opened.Where(static t => !t.Closed).Select(static t => t.Id);

    private static SessionRowView Session(string id, string state = "running") => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, state, Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: "t-" + id, Pid: null);

    [Fact]
    public async Task Only_the_shown_pane_has_a_terminal_open()
    {
        _sessions.AddRange([Session("a"), Session("b", "asking")]);
        using var wall = Wall();

        await wall.Refresh(Cancel);
        Assert.Empty(_opened);
        wall.Show();

        Assert.Equal(["a"], Streaming);
        wall.Select("claude-code/b");
        Assert.Equal(["b"], Streaming);
        wall.Hide();
        Assert.Empty(Streaming);
    }

    [Fact]
    public async Task A_swipe_steps_to_the_next_pane_and_stops_at_the_ends()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        wall.Step(-1);
        Assert.Equal(["a"], Streaming);
        wall.Step(1);
        wall.Step(1);

        Assert.Equal(["b"], Streaming);
        Assert.Equal([false, true], wall.Pills.Select(static p => p.IsSelected));
        Assert.Equal(2, _opened.Count);
    }

    [Fact]
    public async Task A_refresh_keeps_the_open_terminal_and_moves_on_when_its_session_ended()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        await wall.Refresh(Cancel);
        _ = Assert.Single(_opened);

        _sessions.RemoveAt(0);
        await wall.Refresh(Cancel);
        Assert.Equal(["b"], Streaming);

        _sessions.Clear();
        await wall.Refresh(Cancel);
        Assert.Empty(Streaming);
        Assert.Equal((null, PhoneWallViewModel.NoSessions), (wall.Pane, wall.Message));
    }

    [Fact]
    public async Task A_failed_read_says_why_and_keeps_the_pane()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        _refused = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        await wall.Refresh(Cancel);

        Assert.Equal(["a"], Streaming);
        Assert.Contains("not running", wall.Message, StringComparison.Ordinal);
    }

    private sealed class FakeTerminal(string id) : IWallTerminal
    {
        public string Id { get; } = id;

        public bool Closed { get; private set; }

        public Control View => null!;

        public void Dispose() => Closed = true;
    }
}
