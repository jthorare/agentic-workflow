using Avalonia.Controls;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The wall while the computer is away: the pictures stay and nothing streams; leaving closes it as ever.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneWallOutageTests : IDisposable
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));
    private readonly List<FakeTerminal> _opened = [];
    private readonly PhoneWallViewModel _wall;

    public PhoneWallOutageTests()
    {
        _wall = new PhoneWallViewModel(
            static _ => Task.FromResult<Result<SessionList>>(new SessionList([Session("a"), Session("b")], [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            _ =>
            {
                var terminal = new FakeTerminal();
                _opened.Add(terminal);
                return terminal;
            },
            _rig.Clock);
        _rig.Tabs =
        [
            new PhoneTabKind("Wall", _ => _wall, static () => new object()),
            new PhoneTabKind("Other", static _ => new Other(), static () => new object()),
        ];
    }

    private int Streaming => _opened.Count(static t => !t.Closed);

    public void Dispose() => _wall.Dispose();

    [Fact]
    public void The_panes_stay_while_the_link_is_made_again_and_nothing_streams() => Flow(async home =>
    {
        var pane = Assert.Single(_wall.Panes);

        await Drop(home);

        Assert.Same(pane, Assert.Single(_wall.Panes));
        Assert.Equal(0, Streaming);
        Assert.Equal(PhoneTone.Neutral, pane.Tone);
        Assert.All(_wall.Pills, static pill => Assert.Equal(PhoneTone.Neutral, pill.Tone));
    });

    [Fact]
    public void The_terminals_go_on_with_the_new_link_and_none_is_left_over_after_several_drops() => Flow(async home =>
    {
        for (var i = 0; i < 4; i++)
        {
            await Drop(home);
            Assert.Equal((1, 0), (_wall.Panes.Count, Streaming));
            await Back(home);
            Assert.Equal((1, 1), (_wall.Panes.Count, Streaming));
            Assert.Equal(PhoneTone.Ok, _wall.Panes[0].Tone);
        }

        Assert.Equal(5, _opened.Count);
    });

    [Fact]
    public void A_link_that_gave_up_keeps_the_panes_as_the_other_pages_do() => Flow(async home =>
    {
        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => home.CanRetry, clock: true);

        _ = Assert.Single(_wall.Panes);
        Assert.Equal(0, Streaming);
    });

    [Fact]
    public void Leaving_the_tab_while_the_computer_is_away_closes_the_panes() => Flow(async home =>
    {
        await Drop(home);

        home.Tab = "Other";
        Assert.Empty(_wall.Panes);
        home.Tab = "Wall";

        Assert.Empty(_wall.Panes);
        await Back(home);
        Assert.Equal((1, 1), (_wall.Panes.Count, Streaming));
    });

    [Fact]
    public void The_app_in_the_background_keeps_no_pane_and_dials_nothing_until_it_is_back() => Flow(async home =>
    {
        await Drop(home);

        await _rig.App.Leave();
        Assert.Empty(_wall.Panes);
        _rig.Clock.Advance(TimeSpan.FromMinutes(1));
        _ = Assert.Single(_opened);
        await _rig.App.Return();

        await Back(home);
        Assert.Equal((1, 2), (Streaming, _opened.Count));
    });

    [Fact]
    public void A_link_that_is_closed_keeps_no_pane() => Flow(async home =>
    {
        await Drop(home);

        await _rig.App.Session.Disconnect(PhoneRig.Studio.Id);

        await _rig.Until(() => _wall.Panes.Count == 0);
        Assert.Equal(0, Streaming);
    });

    private async Task Drop(HomeViewModel home)
    {
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);
    }

    private async Task Back(HomeViewModel home) => await _rig.Until(() => home.IsLive, clock: true);

    private void Flow(Func<HomeViewModel, Task> flow) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => _wall.Panes.Count == 1, clock: true);
        await flow(home);
    });

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: "t-" + id, Pid: null);

    private sealed class FakeTerminal : IWallTerminal
    {
        public bool Closed { get; private set; }

        public Control View => null!;

        public void Dispose()
        {
            Assert.False(Closed, "disposed twice");
            Closed = true;
        }
    }

    private sealed class Other : Aw.Sindri.Ui.ViewModels.ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
