using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>The time a launch's worktree takes does not count against the limit on the launch.</summary>
public sealed partial class LauncherServiceTests
{
    // a checkout of a large repo on a busy computer takes longer than a session's start may
    [Fact]
    public async Task A_launch_whose_checkout_outlasts_the_launch_limit_starts()
    {
        await Boot();
        using var caller = _rig.Caller();
        var (running, asked, answer) = await Hanging();

        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(20));
        asked.MakingWorktree?.Invoke(true);
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(100));
        asked.MakingWorktree?.Invoke(false);
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(20));
        _ = answer.TrySetResult();

        Assert.True(await running);
        Assert.Empty(_rig.Failures);
        _ = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted));
    }

    [Theory]
    [InlineData(false, 121)]   // the checkout itself never ends
    [InlineData(true, 31)]     // the session never starts after it
    public async Task A_launch_that_hangs_in_or_after_its_checkout_is_009(bool made, int seconds)
    {
        await Boot();
        using var caller = _rig.Caller();
        var (running, asked, _) = await Hanging();
        Assert.NotNull(asked.MakingWorktree);
        asked.MakingWorktree(true);
        if (made)
        {
            asked.MakingWorktree(false);
        }

        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(seconds - 2));
        Assert.False(running.IsCompleted);
        _rig.Slice.Clock.Advance(TimeSpan.FromSeconds(2));

        Assert.False(await running);
        Expect.Equal(SindriErrors.LaunchTimedOut.Code, Assert.Single(_rig.Failures).Code);
        asked.MakingWorktree(false);   // the launcher's clean-up ends after the limit did
    }

    private async Task<(Task<bool> Running, LaunchRequest Asked, TaskCompletionSource Answer)> Hanging()
    {
        var pending = await Filed(_a);
        var answer = new TaskCompletionSource();
        _rig.Launcher.Hold = answer.Task;
        var running = _rig.Launch(pending);
        await LauncherRig.Until(() => _rig.Launcher.Requests.Count == 1);
        return (running, _rig.Launcher.Requests[0], answer);
    }
}
