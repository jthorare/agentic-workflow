using Avalonia.Controls;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The wall while the computer is away: the pictures stay and nothing streams; leaving closes it as ever.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneWallOutageTests : IDisposable
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));
    private readonly List<FakeTerminal> _opened = [];
    private readonly PhoneWallViewModel _wall;
    private bool _made;
    private TaskCompletionSource<Result<SessionList>>? _unanswered;

    public PhoneWallOutageTests()
    {
        _wall = Wall();
        _rig.Tabs =
        [
            // the first computer's wall is the one the tests watch; another computer gets its own
            new PhoneTabKind("Wall", _ => _made ? Wall() : First(), static () => new object()),
            new PhoneTabKind("Other", static _ => new Other(), static () => new object()),
        ];
    }

    private PhoneWallViewModel First()
    {
        _made = true;
        return _wall;
    }

    private static SessionList Two() => new([Session("a"), Session("b")], [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch);

    private PhoneWallViewModel Wall() => new(
        _ => _unanswered?.Task ?? Task.FromResult<Result<SessionList>>(Two()),
        _ =>
        {
            var terminal = new FakeTerminal();
            _opened.Add(terminal);
            return terminal;
        },
        _rig.Clock);

    private int Streaming => _opened.Count(static t => !t.Closed);

    public void Dispose() => _wall.Dispose();

    [Fact]
    public void The_panes_stay_while_the_link_is_made_again_and_nothing_streams() => Flow(async home =>
    {
        var pane = Assert.Single(_wall.Panes);

        await Drop(home);

        Assert.Same(pane, Assert.Single(_wall.Panes));
        Assert.Equal(0, Streaming);
        Assert.Equal((PhoneTone.Neutral, string.Empty), (pane.Tone, pane.State));
        NoDotSaysLive();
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
            // why: a state is claimed again only once a read has answered; this rig has no tab that reads at once
            await _rig.Until(() => _wall.Panes[0].Tone == PhoneTone.Ok, clock: true);
        }

        Assert.Equal(5, _opened.Count);
    });

    [Fact]
    public void A_link_that_gave_up_keeps_the_panes_as_the_other_pages_do()
    {
        _rig.KeepTrying = false;   // why: the app's own link gives up only when the phone can't use its key
        Flow(async home =>
        {
            _rig.Machine.Reachable = false;
            _rig.Transport.Drop();
            await _rig.Until(() => home.CanRetry, clock: true);

            _ = Assert.Single(_wall.Panes);
            Assert.Equal(0, Streaming);
        });
    }

    [Fact]
    public void Leaving_the_tab_while_the_computer_is_away_closes_the_panes() => Flow(async home =>
    {
        await Drop(home);

        home.Tab = "Other";
        Assert.Empty(_wall.Panes);
        home.Tab = "Wall";

        Assert.Empty(_wall.Panes);
        NoDotSaysLive();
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
        Assert.False(home.IsLive);
        NoDotSaysLive();

        await Back(home);
        Assert.Equal((1, 2), (Streaming, _opened.Count));
    });

    [Fact]
    public void A_drop_behind_another_tab_leaves_no_state_claimed_until_the_wall_was_read() => Flow(async home =>
    {
        home.Tab = "Other";
        await Drop(home);
        await Back(home);
        _unanswered = new();

        home.Tab = "Wall";

        Assert.Equal((PhoneTone.Neutral, string.Empty), (_wall.Panes[0].Tone, _wall.Panes[0].State));
        NoDotSaysLive();
        _unanswered.SetResult(Two());
        await _rig.Until(() => _wall.Panes[0].Tone == PhoneTone.Ok, clock: true);
    });

    [Fact]
    public void A_link_that_is_closed_keeps_no_pane() => Flow(async home =>
    {
        await Drop(home);

        await _rig.App.Session.Disconnect(PhoneRig.Studio.Id);

        await _rig.Until(() => _wall.Panes.Count == 0);
        Assert.Equal(0, Streaming);
    });

    [Fact]
    public void Another_computer_chosen_while_the_first_is_away_never_shows_its_picture() => Flow(async home =>
    {
        var first = Assert.Single(_wall.Panes);
        await _rig.Known(PhoneRig.Work);
        await Drop(home);

        await home.OpenComputers.Run();
        await _rig.Tap(row: 1);
        await _rig.Until(() => _rig.App.Screen is HomeViewModel next && next.Computer == PhoneRig.Work && next.IsLive, clock: true);

        Assert.Empty(_wall.Panes);
        var other = Assert.IsType<PhoneWallViewModel>(_rig.On<HomeViewModel>().Pages[0].Model);
        Assert.NotSame(_wall, other);
        Assert.DoesNotContain(first, other.Panes);
    });

    private void NoDotSaysLive()
    {
        Assert.NotEmpty(_wall.Pills);
        Assert.All(_wall.Pills, static pill => Assert.Equal(PhoneTone.Neutral, pill.Tone));
    }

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

    private sealed class Other : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
