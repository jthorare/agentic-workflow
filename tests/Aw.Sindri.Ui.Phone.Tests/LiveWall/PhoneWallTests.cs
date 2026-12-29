using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The phone's Live Wall: one pane at a time, and only that pane has a terminal open.</summary>
[Lane(TestLane.Unit)]
public sealed partial class PhoneWallTests
{
    private readonly List<FakeTerminal> _opened = [];
    private readonly List<SessionRowView> _sessions = [];
    private readonly FakeTimeProvider _clock = new();
    private Error? _refused;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private PhoneWallViewModel Wall() => new(
        _ => Task.FromResult<Result<SessionList>>(_refused is { } no ? no : new SessionList([.. _sessions], [], [], new SessionListCounts(_sessions.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
        target =>
        {
            var terminal = new FakeTerminal(target.Id);
            _opened.Add(terminal);
            return terminal;
        },
        _clock);

    private IEnumerable<string> Streaming => _opened.Where(static t => !t.Closed).Select(static t => t.Id);

    private static SessionRowView Session(string id, string state = "running") => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, state, Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: "t-" + id, Pid: null);

    [Fact]
    public async Task Only_the_shown_pane_has_a_terminal_open()
    {
        _sessions.AddRange([Session("a"), Session("b", "asking")]);
        using var wall = Wall();

        await wall.Refresh(Cancel);
        Assert.Empty(_opened);
        wall.Show();

        Assert.Equal(["a"], Streaming, StringComparer.Ordinal);
        wall.Select("claude-code/b");
        Assert.Equal(["b"], Streaming, StringComparer.Ordinal);
        wall.Hide();
        Assert.Empty(Streaming);
    }

    [Fact]
    public async Task No_state_is_claimed_until_a_read_after_a_lost_link_has_answered()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        wall.LinkLost();
        wall.Keep(picture: true);
        wall.Hide();
        wall.Show();
        Assert.Equal((PhoneTone.Neutral, string.Empty), (wall.Panes[0].Tone, wall.Panes[0].State));
        Assert.Equal(PhoneTone.Neutral, Assert.Single(wall.Pills).Tone);

        await wall.Refresh(Cancel);
        Assert.Equal((PhoneTone.Ok, "Running"), (wall.Panes[0].Tone, wall.Panes[0].State));
    }

    [Fact]
    public async Task A_failed_read_takes_back_what_the_states_claimed()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        _refused = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        await wall.Refresh(Cancel);
        Assert.Equal((PhoneTone.Neutral, string.Empty), (wall.Panes[0].Tone, wall.Panes[0].State));
        Assert.Equal(PhoneTone.Neutral, Assert.Single(wall.Pills).Tone);

        _refused = null;
        await wall.Refresh(Cancel);
        Assert.Equal(PhoneTone.Ok, wall.Panes[0].Tone);
    }

    [Fact]
    public async Task A_swipe_steps_to_the_next_pane_and_stops_at_the_ends()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        wall.Step(-1);
        Assert.Equal(["a"], Streaming, StringComparer.Ordinal);
        wall.Step(1);
        wall.Step(1);

        Assert.Equal(["b"], Streaming, StringComparer.Ordinal);
        Assert.Equal([false, true], wall.Pills.Select(static p => p.IsSelected));
        Assert.Equal(2, _opened.Count);
    }

    [Fact]
    public async Task A_refresh_keeps_the_open_terminal_and_an_ended_session_stays_until_another_is_picked()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        await wall.Refresh(Cancel);
        _ = Assert.Single(_opened);

        _sessions.RemoveAt(0);
        await wall.Refresh(Cancel);
        Assert.Equal(["a"], Streaming, StringComparer.Ordinal);
        Assert.Equal("Ended", wall.Panes[0].State);

        wall.Select("claude-code/b");
        Assert.Equal(["b"], Streaming, StringComparer.Ordinal);
        Assert.Equal(["t-b"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task With_two_panes_one_swipe_turns_the_page()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c"), Session("d")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);

        wall.Step(1);
        Assert.Equal(["c", "d"], Streaming, StringComparer.Ordinal);
        wall.Step(1);
        Assert.Equal(["c", "d"], Streaming, StringComparer.Ordinal);
        wall.Step(-1);

        Assert.Equal(["a", "b"], Streaming, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_ended_session_is_gone_after_leaving_the_tab()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.Clear();
        await wall.Refresh(Cancel);

        wall.Hide();
        wall.Show();

        Assert.Empty(Streaming);
        Assert.Empty(wall.Pills);
        await wall.Refresh(Cancel);
        Assert.Equal(PhoneWallViewModel.NoSessions, wall.Message);
    }

    [Fact]
    public async Task With_two_panes_a_swipe_away_from_an_ended_session_shows_the_next_two()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c"), Session("d")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.RemoveAt(0);
        await wall.Refresh(Cancel);

        wall.Step(1);

        Assert.Equal(["c", "d"], Streaming, StringComparer.Ordinal);
        Assert.Equal(["a", "b", "c", "d"], _opened.Select(static t => t.Id), StringComparer.Ordinal);
        wall.Step(-1);
        Assert.Equal(["b", "c"], Streaming.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_height_change_keeps_the_two_panes_that_show()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c"), Session("d")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);
        wall.Step(1);
        _sessions.RemoveAt(0);
        await wall.Refresh(Cancel);
        wall.Select("claude-code/d");

        wall.SetWidth(866);   // the keyboard came up: the tab is lower, as wide as before

        Assert.Equal(["c", "d"], Streaming, StringComparer.Ordinal);
        Assert.Equal(4, _opened.Count);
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

        Assert.Equal(["a"], Streaming, StringComparer.Ordinal);
        Assert.Contains("not running", wall.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_wall_streams_only_while_its_tab_shows()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();

        await wall.Reload.Run();
        Assert.Empty(_opened);
        wall.Shown(on: true);
        Assert.Equal(["a"], Streaming, StringComparer.Ordinal);
        wall.Shown(on: false);

        Assert.Empty(Streaming);
    }

    [Fact]
    public async Task An_opened_phone_shows_two_panes_and_keeps_the_one_already_open()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        wall.SetWidth(866);
        Assert.Equal(["a", "b"], Streaming, StringComparer.Ordinal);
        Assert.Equal([true, true, false], wall.Pills.Select(static p => p.IsSelected));
        wall.SetWidth(466);

        Assert.Equal(["a"], Streaming, StringComparer.Ordinal);
        Assert.Equal(2, _opened.Count);
    }

    [Fact]
    public async Task A_list_that_comes_back_in_another_order_opens_no_new_terminal()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);

        _sessions.Reverse();
        await wall.Refresh(Cancel);

        Assert.Equal(2, wall.Panes.Count);
        Assert.Equal(2, _opened.Count);
        Assert.Equal(2, Streaming.Count());
    }

    [Fact]
    public async Task A_new_session_shows_while_the_tab_is_up_and_nothing_is_read_after_it()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.Shown(on: true);
        await wall.Reload.Run();

        _sessions.Add(Session("b"));
        _clock.Advance(PhoneWallViewModel.Every);
        Assert.Equal(2, wall.Pills.Count);
        wall.Shown(on: false);
        _sessions.Add(Session("c"));
        _clock.Advance(PhoneWallViewModel.Every);

        Assert.Equal(2, wall.Pills.Count);
    }

    [Fact]
    public async Task Turning_or_closing_the_phone_while_the_computer_is_away_dials_nothing_and_keeps_the_picked_pane()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);
        wall.Select("claude-code/b");
        var picked = wall.Panes[1];

        wall.Keep(picture: true);
        wall.Shown(on: false);
        Assert.Equal(2, wall.Panes.Count);
        wall.SetWidth(381);
        Assert.Same(picked, Assert.Single(wall.Panes));
        wall.SetWidth(866);
        _ = Assert.Single(wall.Panes);
        Assert.Equal(2, _opened.Count);
        Assert.Empty(Streaming);

        wall.Keep(picture: false);
        wall.Shown(on: true);
        Assert.Equal(2, wall.Panes.Count);
        Assert.Equal(2, Streaming.Count());
    }

    [Fact]
    public async Task A_session_that_ended_shows_its_last_picture_only_until_the_link_is_back()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.RemoveAt(0);
        await wall.Refresh(Cancel);

        wall.Keep(picture: true);
        wall.Shown(on: false);
        Assert.Equal(string.Empty, Assert.Single(wall.Panes).State);
        wall.Keep(picture: false);
        wall.Shown(on: true);

        Assert.Equal(["b"], Streaming, StringComparer.Ordinal);
        Assert.Equal(["t-b"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_read_that_fails_after_the_link_went_puts_no_line_over_the_pictures()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        wall.Keep(picture: true);
        wall.Shown(on: false);

        _refused = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        await wall.Refresh(Cancel);

        Assert.Equal(string.Empty, wall.Message);
    }

    [Fact]
    public void Live_Wall_is_a_tab_of_a_connected_computer() => Assert.Contains("Wall", PhoneTabs.All.Select(static t => t.Label), StringComparer.Ordinal);

    private sealed class FakeTerminal(string id) : IWallTerminal
    {
        public string Id { get; } = id;

        public bool Closed { get; private set; }

        public Control View => null!;

        public void Dispose()
        {
            Assert.False(Closed, "disposed twice");
            Closed = true;
        }
    }
}
