using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What the app asks a computer in a minute that nobody touches it: only for what somebody can see.</summary>
[Trait("Lane", "integration")]
public sealed class IdleReadsTests
{
    private const string Sessions = "GET /sindri/sessions";
    private const string Events = "GET /sindri/events";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void The_Wall_reads_on_its_clock_only_while_it_is_the_tab_that_shows() => _rig.Run(async () =>
    {
        var home = await OnTheWall();
        Assert.InRange((await AMinute()).Sessions, 10, 14);

        home.Tab = "Needs You";

        Assert.Equal(0, (await AMinute()).Sessions);
    });

    [Fact]
    public void Nothing_is_read_while_another_page_covers_the_computer() => _rig.Run(async () =>
    {
        var home = await OnTheWall();

        await home.OpenComputers.Run();

        _ = Assert.IsType<ComputersViewModel>(_rig.App.Screen);
        await PassTheWait();
        Assert.Equal(0, (await AMinute()).All);

        await _rig.Tap();

        Assert.Same(home, _rig.App.Screen);
        Assert.InRange((await AMinute()).Sessions, 10, 14);
    });

    [Fact]
    public void Nothing_is_read_while_the_app_is_away_also_from_the_list_of_computers() => _rig.Run(async () =>
    {
        var home = await OnTheWall();
        await _rig.App.Leave();
        Assert.Equal(0, (await AMinute()).All);
        await _rig.App.Return();
        await home.OpenComputers.Run();
        await PassTheWait();
        await _rig.App.Leave();

        await _rig.App.Return();

        Assert.Equal(0, (await AMinute()).All);
    });

    private async Task<HomeViewModel> OnTheWall()
    {
        // why: with something to read and a stream that stays open, the only reads left are the ones on a clock
        Waits.Decisions(_rig.Sindri, risky: false);
        _rig.Sindri.On(Events, string.Empty);
        _ = _rig.Sindri.Open.Add(Events);
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive);
        home.Tab = "Wall";
        return home;
    }

    // A page over the tabs has to stay for a while before their reads stop.
    private async Task PassTheWait()
    {
        _rig.Clock.Advance(TimeSpan.FromSeconds(31));
        await Turn();
    }

    // What was asked in sixty seconds, after what was already on its way ended.
    private async Task<(int All, int Sessions)> AMinute()
    {
        await Turn();
        var (all, sessions) = (_rig.Sindri.Calls.Count, Read());
        for (var second = 0; second < 60; second++)
        {
            _rig.Clock.Advance(TimeSpan.FromSeconds(1));
            await Turn();
        }

        return (_rig.Sindri.Calls.Count - all, Read() - sessions);
    }

    private int Read() => _rig.Sindri.Calls.Count(static call => string.Equals(call, Sessions, StringComparison.Ordinal));

    // why: a timer that fired goes on here only when this thread is free
    private static Task Turn() => Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}
