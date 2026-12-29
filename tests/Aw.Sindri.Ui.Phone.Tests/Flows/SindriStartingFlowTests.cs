using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A computer whose Sindri just started (issue 6055): the screen says so in one line and the phone tries again by itself.</summary>
[Trait("Lane", "unit")]
public sealed class SindriStartingFlowTests
{
    private const string Line = "studio-mac is still starting. This phone tries again by itself.";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));

    [Fact]
    public void An_opening_port_says_the_computer_is_starting_and_connects_without_a_tap() => Flow(async () =>
    {
        var (connecting, tap) = await Waiting();
        var from = _rig.Clock.GetUtcNow();
        Assert.Equal((Line, 1), (connecting.Note, Reads()));

        Open();
        await _rig.Until(() => _rig.App.Screen is HomeViewModel, clock: true);

        Assert.InRange((_rig.Clock.GetUtcNow() - from).TotalSeconds, 10, 30);
        Assert.Equal(2, Reads());
        await tap;
    });

    [Fact]
    public void The_line_stays_while_the_next_try_is_on_its_way() => Flow(async () =>
    {
        var (connecting, tap) = await Waiting();

        _rig.Gate.PauseAt(FakeStep.Open);
        var dialling = _rig.Gate.Reached(FakeStep.Open);
        await _rig.Until(() => dialling.IsCompleted, clock: true);

        Assert.Equal((Line, true), (connecting.Note, connecting.HasNote));
        await connecting.Cancel.Run();
        await tap;
    });

    [Fact]
    public void Cancel_ends_the_tries() => Flow(async () =>
    {
        var (connecting, tap) = await Waiting();
        await connecting.Cancel.Run();
        await tap;

        await Pass(TimeSpan.FromMinutes(1));

        Assert.Equal(1, Reads());
        _ = _rig.On<ComputersViewModel>();
    });

    [Fact]
    public void After_a_cancel_picking_another_computer_dials_only_that_one() => Flow(async () =>
    {
        var (connecting, tap) = await Waiting();
        await connecting.Cancel.Run();
        await tap;
        Open();
        await _rig.Tap(1);
        _ = await _rig.Until<HomeViewModel>();
        var reads = Reads();

        await Pass(TimeSpan.FromSeconds(30));

        Assert.Equal((reads, LinkPhase.Idle), (Reads(), _rig.LinkPhaseOf(0)));
    });

    [Fact]
    public void A_port_that_stays_closed_shows_its_failure_and_is_not_called_starting() => Flow(async () =>
    {
        (_rig.Machine.Listening, _rig.Machine.ClosedReason) = (false, "another program holds the port");
        await _rig.Tap();

        var failure = await _rig.Until<FailureViewModel>();

        Assert.DoesNotContain("starting", failure.Title + string.Join(' ', failure.Lines), StringComparison.Ordinal);
        Assert.Contains("'sindri remote status'", string.Join(' ', failure.Lines), StringComparison.Ordinal);
    });

    // why: the tap ends only when its connect does, and that waits on the clock: a test holds it and awaits it at its end
    private async Task<(ConnectingViewModel Screen, Task Tap)> Waiting()
    {
        (_rig.Machine.Listening, _rig.Machine.PortOpening) = (false, true);
        var tap = _rig.Tap();
        var connecting = await _rig.Until<ConnectingViewModel>();
        await _rig.Until(() => connecting.HasNote);
        return (connecting, tap);
    }

    private void Open() => (_rig.Machine.Listening, _rig.Machine.PortOpening) = (true, false);

    private int Reads() => _rig.Transport.Commands.Count(static c => string.Equals(c, SindriCommands.Status, StringComparison.Ordinal));

    // why: a second at a time, so that a try the clock would start gets its turn to run
    private async Task Pass(TimeSpan time)
    {
        for (var second = 0; second < time.TotalSeconds; second++)
        {
            _rig.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(2), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }

    private void Flow(Func<Task> body) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        await body();
    });
}
