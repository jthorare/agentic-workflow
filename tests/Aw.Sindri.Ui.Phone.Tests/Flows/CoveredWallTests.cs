using Avalonia.Controls;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The wall under another page: a short look keeps it as it is, a long one stops it.</summary>
[Trait("Lane", "unit")]
public sealed class CoveredWallTests : IDisposable
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));
    private readonly PhoneWallViewModel _wall;
    private int _reads;
    private int _dials;
    private PhoneTabContext? _context;

    public CoveredWallTests()
    {
        _wall = new PhoneWallViewModel(
            _ =>
            {
                _reads++;
                return Task.FromResult<Result<SessionList>>(new SessionList([Session("a")], [], [], new SessionListCounts(1, 0, 0), Empty: null, DateTimeOffset.UnixEpoch));
            },
            _ =>
            {
                _dials++;
                return new FakeTerminal();
            },
            _rig.Clock);
        _rig.Tabs = [new PhoneTabKind(
            "Wall",
            context =>
            {
                _context = context;
                return _wall;
            },
            static () => new object())];
    }

    public void Dispose() => _wall.Dispose();

    [Fact]
    public void A_short_look_at_the_computers_keeps_the_pane_and_dials_nothing() => Flow(async home =>
    {
        var pane = Assert.Single(_wall.Panes);
        var dials = _dials;

        await home.OpenComputers.Run();
        _rig.Clock.Advance(TimeSpan.FromSeconds(5));
        await Turn();
        await _rig.Tap();
        _rig.Clock.Advance(TimeSpan.FromMinutes(1));
        await Turn();

        Assert.Same(pane, Assert.Single(_wall.Panes));
        Assert.Equal(dials, _dials);
    });

    [Fact]
    public void A_link_that_comes_back_under_the_cover_reads_and_dials_once_at_the_return() => Flow(async home =>
    {
        await home.OpenComputers.Run();
        await PassTheWait();
        var (reads, dials) = (_reads, _dials);

        _rig.Transport.Drop();
        await _rig.Until(() => _rig.LinkPhaseOf(0) != LinkPhase.Connected);
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
        _rig.Clock.Advance(TimeSpan.FromMinutes(1));
        await Turn();
        Assert.Equal((reads, dials), (_reads, _dials));

        await _rig.Tap();
        _rig.Clock.Advance(TimeSpan.FromSeconds(6));   // the wall reads its list on a 5 s clock
        await Turn();

        Assert.Equal((reads + 1, dials + 1), (_reads, _dials));
    });

    [Fact]
    public void Another_computer_tapped_and_stopped_leaves_the_first_ones_tabs_off_under_the_list() => Flow(async home =>
    {
        await home.OpenComputers.Run();
        await PassTheWait();
        await _rig.Tap(row: 1);
        var question = await _rig.Until<FingerprintViewModel>();
        await question.Stop.Run();
        await PassTheWait();
        var (reads, dials) = (_reads, _dials);

        await _rig.App.Leave();
        await _rig.App.Return();
        _rig.Clock.Advance(TimeSpan.FromSeconds(20));
        await Turn();

        _ = Assert.IsType<ComputersViewModel>(_rig.App.Screen);
        Assert.Equal((reads, dials), (_reads, _dials));
    });

    // why: a chat or the start form writes no ledger event, so nothing else reads the list again before the wall's own clock does
    [Fact]
    public void A_wall_that_comes_back_from_under_a_sheet_reads_at_once() => Flow(async home =>
    {
        _context!.Show(new PhonePage("Chat", new Sheet(), static () => new object()));
        var reads = _reads;

        await home.CloseSheet.Run();
        await Turn();

        Assert.Equal(reads + 1, _reads);
    });

    private void Flow(Func<HomeViewModel, Task> flow) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => _wall.Panes.Count == 1, clock: true);
        await flow(home);
    });

    // A page over the tabs has to stay for a while before their reads stop.
    private async Task PassTheWait()
    {
        _rig.Clock.Advance(TimeSpan.FromSeconds(31));
        await Turn();
    }

    // why: a timer that fired goes on here only when this thread is free
    private static Task Turn() => Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: "t-" + id, Pid: null);

    private sealed class Sheet : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => { });
    }

    private sealed class FakeTerminal : IWallTerminal
    {
        public Control View => null!;

        public void Dispose()
        {
        }
    }
}
