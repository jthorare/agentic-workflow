using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The terminals of panes that left the screen: they stay open for a while, a few of them, and none once nobody can come back.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneWallWarmTests
{
    private static readonly TimeSpan _almost = PhoneWallViewModel.WarmFor - TimeSpan.FromSeconds(1);
    private readonly List<FakeTerminal> _opened = [];
    private readonly List<SessionRowView> _sessions = [Session("api"), Session("web"), Session("docs"), Session("jobs"), Session("mail")];
    private readonly FakeTimeProvider _clock = new();

    private IEnumerable<string> Open => _opened.Where(static t => !t.Closed).Select(static t => t.Id).Order(StringComparer.Ordinal);

    [Fact]
    public async Task Switching_back_and_forth_dials_each_session_once_and_shows_the_same_pane()
    {
        using var wall = await Wall();
        var api = Assert.Single(wall.Panes);

        for (var i = 0; i < 10; i++)
        {
            Pick(wall, "web");
            Pick(wall, "api");
            _clock.Advance(_almost);
        }

        Assert.Same(api, Assert.Single(wall.Panes));
        Assert.Equal(["api", "web"], _opened.Select(static t => t.Id), StringComparer.Ordinal);
        Assert.Equal(["api", "web"], Open, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_pane_that_nobody_comes_back_to_closes_when_its_time_is_up()
    {
        using var wall = await Wall();
        Pick(wall, "web");

        _clock.Advance(_almost);
        Assert.Equal(["api", "web"], Open, StringComparer.Ordinal);
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(["web"], Open, StringComparer.Ordinal);
        Pick(wall, "api");
        Assert.Equal(["api", "web", "api"], _opened.Select(static t => t.Id), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Coming_back_starts_the_time_anew()
    {
        using var wall = await Wall();
        Pick(wall, "web");
        _clock.Advance(_almost);
        Pick(wall, "api");
        Pick(wall, "web");

        _clock.Advance(_almost);

        Assert.Equal(["api", "web"], Open, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_pane_left_longest_ago_closes_when_there_are_too_many()
    {
        using var wall = await Wall();

        foreach (var next in (string[])["web", "docs", "api", "jobs", "mail"])
        {
            Pick(wall, next);
        }

        Assert.Equal(["api", "docs", "jobs", "mail"], Open, StringComparer.Ordinal);   // "web" was left first; "api" was looked at again after it
    }

    [Fact]
    public async Task Leaving_the_tab_and_coming_back_soon_dials_nothing()
    {
        using var wall = await Wall();
        var pane = Assert.Single(wall.Panes);

        wall.Shown(on: false);
        Assert.Empty(wall.Panes);
        _clock.Advance(_almost);
        wall.Shown(on: true);

        Assert.Same(pane, Assert.Single(wall.Panes));
        _ = Assert.Single(_opened);
    }

    [Fact]
    public async Task Leaving_the_tab_for_good_closes_the_terminal_after_its_time()
    {
        using var wall = await Wall();

        wall.Shown(on: false);
        _clock.Advance(PhoneWallViewModel.WarmFor);

        Assert.Empty(Open);
    }

    // why: what HomeViewModel says when the app goes to the background or the link drops
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_app_or_the_link_going_away_closes_them_all_at_once(bool picture)
    {
        using var wall = await Wall();
        Pick(wall, "web");

        wall.Reachable(on: false);
        wall.Keep(picture);
        wall.Shown(on: false);

        Assert.Empty(Open);
    }

    [Fact]
    public async Task The_app_going_away_closes_the_panes_of_a_tab_left_a_moment_ago()
    {
        using var wall = await Wall();
        wall.Shown(on: false);

        wall.Reachable(on: false);

        Assert.Empty(Open);
    }

    [Fact]
    public async Task A_session_that_ended_out_of_sight_closes_at_the_next_read()
    {
        using var wall = await Wall();
        Pick(wall, "web");

        _sessions.RemoveAt(0);
        await wall.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal(["web"], Open, StringComparer.Ordinal);
    }

    // why: its picture would come back with "Retry" on it, where a new dial shows the session
    [Fact]
    public async Task A_stream_that_ended_out_of_sight_is_dialled_anew()
    {
        using var wall = await Wall();
        Pick(wall, "web");
        _opened[0].IsOver = true;

        Pick(wall, "api");

        Assert.True(_opened[0].Closed);
        Assert.Equal(["api", "web", "api"], _opened.Select(static t => t.Id), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_lone_pane_has_its_buttons_on_the_row_of_the_pills_and_two_panes_have_their_own()
    {
        using var wall = await Wall();
        Assert.Same(wall.Panes[0], wall.Alone);
        Assert.True(wall.Panes[0].IsAlone);

        wall.SetWidth(866);
        Assert.Null(wall.Alone);
        Assert.DoesNotContain(wall.Panes, static p => p.IsAlone);
        wall.SetWidth(381);

        Assert.Same(Assert.Single(wall.Panes), wall.Alone);
    }

    private static void Pick(PhoneWallViewModel wall, string id) => wall.Select("claude-code/" + id);

    private async Task<PhoneWallViewModel> Wall()
    {
        var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList([.. _sessions], [], [], new SessionListCounts(_sessions.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            target =>
            {
                var terminal = new FakeTerminal(target.Id);
                _opened.Add(terminal);
                return terminal;
            },
            _clock);
        wall.Shown(on: true);
        await wall.Refresh(TestContext.Current.CancellationToken);
        return wall;
    }

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: id, Pid: null);

    private sealed class FakeTerminal(string id) : IWallTerminal
    {
        public string Id { get; } = id;

        public bool Closed { get; private set; }

        public bool IsOver { get; set; }

        public Control View => null!;

        public void Dispose()
        {
            Assert.False(Closed, "disposed twice");
            Closed = true;
        }
    }
}
