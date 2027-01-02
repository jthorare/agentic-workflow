using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Launching;

/// <summary>Many starts at once: a few are set up at a time, the rest wait, and the wait is not counted against a start's own time.</summary>
[Lane(TestLane.Unit)]
public sealed class LaunchQueueTests
{
    private readonly LauncherRig _rig = new();

    private static LaunchId Id(int number) => LaunchId.From("LCH-" + number.ToString("D32", CultureInfo.InvariantCulture));

    private static IEnumerable<LaunchId> Ids(params int[] numbers) => numbers.Select(Id);

    private async Task Boot()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
    }

    private async Task Ask(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await _rig.Request(Id(i));
        }
    }

    // the launcher says when a launch's checkout begins and ends: that time has a limit of its own
    private void Checkouts(int from, bool making)
    {
        foreach (var request in _rig.Launcher.Requests.Skip(from))
        {
            request.MakingWorktree!(making);   // why: the launcher service always passes one
        }
    }

    [Fact]
    public async Task Eight_starts_at_once_are_set_up_two_at_a_time_oldest_first()
    {
        await Boot();
        using var caller = _rig.Caller();
        await Ask(8);

        var first = await _rig.Tick();

        Assert.Equal(Ids(1, 2), first.Select(static p => p.Request.Launch));
        Assert.Empty(await _rig.Tick());   // both places are taken
        Assert.True(await _rig.Launch(first[0]));
        Assert.Equal(Ids(3), (await _rig.Tick()).Select(static p => p.Request.Launch));
    }

    // the burst of 2027-01-01: every start takes 50 s, so the last one waits far longer than a start may take
    [Fact]
    public async Task A_burst_of_slow_starts_all_start()
    {
        await Boot();
        using var caller = _rig.Caller();
        await Ask(8);

        for (var started = 0; started < 8;)
        {
            var due = await _rig.Tick();
            Assert.Equal(2, due.Count);
            var slow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _rig.Launcher.Hold = slow.Task;
            var asked = _rig.Launcher.Requests.Count;
            var one = _rig.Launch(due[0]);
            await LauncherRig.Until(() => _rig.Launcher.Requests.Count == asked + 1);
            var two = _rig.Launch(due[1]);
            await LauncherRig.Until(() => _rig.Launcher.Requests.Count == asked + 2);
            Checkouts(asked, making: true);
            _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(50));
            Checkouts(asked, making: false);
            Assert.Empty(await _rig.Tick());
            slow.SetResult();
            Assert.True(await one);
            Assert.True(await two);
            started += 2;
        }

        Assert.Empty(_rig.Failures);
    }

    [Fact]
    public async Task A_failed_start_gives_its_place_to_the_next()
    {
        await Boot();
        using var caller = _rig.Caller();
        await Ask(3);
        var due = await _rig.Tick();
        _rig.Launcher.FailNextWith(SindriErrors.LaunchAgentMissing.With("gone"));

        Assert.False(await _rig.Launch(due[0]));

        Assert.Equal(Ids(3), (await _rig.Tick()).Select(static p => p.Request.Launch));
    }

    [Fact]
    public async Task A_start_that_waited_too_long_fails_and_says_why()
    {
        await Boot();
        using var caller = _rig.Caller();
        await Ask(3);
        var due = await _rig.Tick();
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _rig.Launcher.Hold = never.Task;
        _rig.Timings = _rig.Timings with { LaunchLimit = TimeSpan.FromHours(1) };
        var stuck = new[] { _rig.Launch(due[0]), _rig.Launch(due[1]) };
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 2);

        _rig.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Empty(await _rig.Tick());

        var failed = Assert.Single(_rig.Failures);
        Assert.Equal((Id(3), SindriErrors.LaunchInterrupted.Code), (failed.Launch, failed.Code));
        Assert.Contains("waited", failed.Message, StringComparison.Ordinal);
        never.SetResult();
        Assert.All(await Task.WhenAll(stuck), Assert.True);
    }

    // why: it opens a window on a session that runs already, so it makes no checkout
    [Fact]
    public async Task An_attach_waits_for_no_place()
    {
        await Boot();
        using var caller = _rig.Caller();
        await Ask(3);
        await _rig.Request(Id(4), LaunchMode.Attach);

        Assert.Equal(Ids(1, 2, 4), (await _rig.Tick()).Select(static p => p.Request.Launch));
    }

    [Fact]
    public async Task A_start_on_a_busy_computer_may_take_eighty_seconds()
    {
        await Boot();
        using var caller = _rig.Caller();
        await Ask(1);
        var due = Assert.Single(await _rig.Tick());
        var slow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _rig.Launcher.Hold = slow.Task;
        var running = _rig.Launch(due);
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 1);

        Checkouts(from: 0, making: true);
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(80));
        Checkouts(from: 0, making: false);
        slow.SetResult();

        Assert.True(await running);
        Assert.Empty(_rig.Failures);
    }
}
