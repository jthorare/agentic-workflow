using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>What the Wall says about an agent just started, and that no pane changes under a person who types.</summary>
[Lane(TestLane.Unit)]
public sealed class StartSaidTests
{
    private readonly List<SessionRowView> _sessions = [Session("a")];
    private readonly FakeTimeProvider _clock = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, id, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: id, Pid: null);

    private async Task<PhoneWallViewModel> Started(bool typing = false)
    {
        var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList([.. _sessions], [], [], new SessionListCounts(_sessions.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            static _ => new Silent(),
            _clock);
        wall.Show();
        await wall.Refresh(Cancel);
        wall.IsTypingThere = typing;
        wall.Follow("sindri-k1");
        return wall;
    }

    private static string Shown(PhoneWallViewModel wall) => Assert.Single(wall.Panes).Name;

    [Fact]
    public async Task The_wall_says_that_the_new_agent_is_starting_until_it_shows_it()
    {
        using var wall = await Started();
        Assert.Equal(PhoneWallViewModel.Starting, wall.StartedLine);

        _sessions.Add(Session("sindri-k1"));
        await wall.Refresh(Cancel);

        Assert.Equal((string.Empty, "sindri-k1"), (wall.StartedLine, Shown(wall)));
    }

    [Fact]
    public async Task A_person_who_types_keeps_the_pane_and_is_offered_the_new_agent()
    {
        using var wall = await Started(typing: true);
        _sessions.Add(Session("sindri-k1"));
        await wall.Refresh(Cancel);
        wall.IsTypingThere = false;
        await wall.Refresh(Cancel);

        Assert.Equal((PhoneWallViewModel.Ready, true, "a"), (wall.StartedLine, wall.CanShowStarted, Shown(wall)));
        wall.ShowStarted.Execute(parameter: null);

        Assert.Equal((string.Empty, false, "sindri-k1"), (wall.StartedLine, wall.CanShowStarted, Shown(wall)));
    }

    [Fact]
    public async Task An_agent_that_never_shows_up_is_said_after_half_a_minute()
    {
        using var wall = await Started();
        _clock.Advance(TimeSpan.FromSeconds(29));
        await wall.Refresh(Cancel);
        Assert.Equal(PhoneWallViewModel.Starting, wall.StartedLine);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await wall.Refresh(Cancel);

        Assert.Equal((PhoneWallViewModel.NotRunning, true), (wall.StartedLine, wall.CanDismissStarted));
        wall.DismissStarted.Execute(parameter: null);
        Assert.Equal(string.Empty, wall.StartedLine);
    }

    [Fact]
    public async Task An_offered_agent_that_ends_is_said_to_be_gone()
    {
        using var wall = await Started(typing: true);
        _sessions.Add(Session("sindri-k1"));
        await wall.Refresh(Cancel);

        _sessions.RemoveAt(1);
        await wall.Refresh(Cancel);

        Assert.Equal((PhoneWallViewModel.NotRunning, false), (wall.StartedLine, wall.CanShowStarted));
    }

    private sealed class Silent : IWallTerminal
    {
        public Control View => null!;

        public void Dispose()
        {
        }
    }
}
