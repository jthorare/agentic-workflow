using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Platform;

/// <summary>LinkLaunch remembers the last refused link or file and repeats it on Retry (#3060).</summary>
[Lane(TestLane.Unit)]
public sealed class LinkLaunchRetryTests
{
    private const string File = "/work/r/notes.md";
    private static readonly Uri _link = new("https://example.test/a");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Retry_is_off_before_any_launch_and_after_a_launch_that_worked()
    {
        var launcher = new FakeLauncher();
        var launch = new LinkLaunch(launcher);
        Assert.False(launch.CanRetry);

        _ = await launch.Open(_link, Token);

        Assert.False(launch.CanRetry);
    }

    [Fact]
    public async Task A_refused_link_can_be_retried_and_the_retry_opens_the_same_link()
    {
        var launcher = new FakeLauncher { Refuse = true };
        var launch = new LinkLaunch(launcher);
        _ = await launch.Open(_link, Token);
        Assert.True(launch.CanRetry);

        launcher.Refuse = false;
        var opened = await launch.Retry(Token);

        Assert.True(opened);
        Assert.Equal([_link.AbsoluteUri], launcher.Opened);
        Assert.False(launch.Failed);
        Assert.False(launch.CanRetry);
    }

    [Fact]
    public async Task A_refused_file_can_be_retried_and_the_retry_opens_the_same_path()
    {
        var launcher = new FakeLauncher { Refuse = true };
        launcher.AddFile(File);
        var launch = new LinkLaunch(launcher);
        _ = await launch.OpenPath(File, Token);
        Assert.True(launch.CanRetry);

        launcher.Refuse = false;
        _ = await launch.Retry(Token);

        Assert.Equal([File], launcher.Opened);
        Assert.False(launch.CanRetry);
    }

    [Fact]
    public async Task A_retry_that_is_refused_again_keeps_the_failure_and_the_retry()
    {
        var launcher = new FakeLauncher { Refuse = true };
        var launch = new LinkLaunch(launcher);
        _ = await launch.Open(_link, Token);

        var opened = await launch.Retry(Token);

        Assert.False(opened);
        Assert.True(launch.Failed);
        Assert.True(launch.CanRetry);
    }

    [Fact]
    public async Task A_failure_the_caller_recorded_has_nothing_to_retry()
    {
        var launcher = new FakeLauncher { Refuse = true };
        var launch = new LinkLaunch(launcher);
        _ = await launch.Open(_link, Token);

        launch.Record(opened: false, "Couldn't copy the path");

        Assert.False(launch.CanRetry);
        Assert.False(await launch.Retry(Token));
    }
}
