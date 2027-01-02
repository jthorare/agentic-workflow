using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>The Wall after a start: it shows the new session's terminal, also when the row changes its id.</summary>
[Lane(TestLane.Unit)]
public sealed class StartWallTests
{
    private readonly List<FakeTerminal> _opened = [];
    private readonly FakeTimeProvider _clock = new();
    private readonly List<SessionRowView> _sessions = [Session("a"), Session("b")];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private PhoneWallViewModel Wall() => new(
        _ => Task.FromResult<Result<SessionList>>(new SessionList([.. _sessions], [], [], new SessionListCounts(_sessions.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
        target =>
        {
            var terminal = new FakeTerminal(target.Id);
            _opened.Add(terminal);
            return terminal;
        },
        _clock);

    // What still streams once the time of the panes that left the screen is up.
    private IEnumerable<string> Streaming()
    {
        _clock.Advance(PhoneWallViewModel.WarmFor);
        return _opened.Where(static t => !t.Closed).Select(static t => t.Id);
    }

    private static SessionRowView Session(string id, string? tmux = null) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, tmux, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: id, Pid: null);

    private async Task<PhoneWallViewModel> Followed()
    {
        var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        wall.Follow("sindri-k1");
        return wall;
    }

    [Fact]
    public async Task The_started_session_is_picked_at_the_first_read_that_has_it()
    {
        using var wall = await Followed();
        await wall.Refresh(Cancel);
        Assert.Equal(["a"], Streaming(), StringComparer.Ordinal);

        _sessions.Add(Session("sindri-k1", "sindri-k1"));
        await wall.Refresh(Cancel);

        Assert.Equal(["sindri-k1"], Streaming(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task It_stays_picked_when_its_row_changes_its_id_and_the_old_one_is_not_left_as_ended()
    {
        using var wall = await Followed();
        _sessions.Add(Session("sindri-k1", "sindri-k1"));
        await wall.Refresh(Cancel);

        _sessions[2] = Session("own", "sindri-k1");
        await wall.Refresh(Cancel);

        Assert.Equal(["own"], Streaming(), StringComparer.Ordinal);
        Assert.Equal(["a", "b", "own"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_person_who_picks_another_session_is_left_there()
    {
        using var wall = await Followed();
        _sessions.Add(Session("sindri-k1", "sindri-k1"));
        await wall.Refresh(Cancel);
        wall.Select("claude-code/b");

        _sessions[2] = Session("own", "sindri-k1");
        await wall.Refresh(Cancel);

        Assert.Equal(["b"], Streaming(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Only_an_empty_wall_that_can_start_agents_has_the_button()
    {
        _sessions.Clear();
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        Assert.False(wall.OffersStart);

        wall.StartAgent = new PhoneCommand(static () => { });
        Assert.True(wall.OffersStart);
        Assert.False(wall.OffersPlus);
        _sessions.Add(Session("a"));
        await wall.Refresh(Cancel);

        Assert.False(wall.OffersStart);
        Assert.True(wall.OffersPlus);
    }

    private sealed class FakeTerminal(string id) : IWallTerminal
    {
        public string Id { get; } = id;

        public bool Closed { get; private set; }

        public Control View => null!;

        public void Dispose() => Closed = true;
    }
}
