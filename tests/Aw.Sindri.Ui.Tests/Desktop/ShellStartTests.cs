using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The shell starts Sindri only when the app opens with it down (first-run decision 2a, #3643): a later outage shows the Start Sindri button.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellStartTests : IDisposable
{
    private readonly InlineUiContext _ui = new();
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly InMemoryPreferencesStore _preferences = new();

    public void Dispose() => _ui.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sindri_stopping_after_the_app_opened_with_it_up_starts_nothing_and_shows_the_button()
    {
        var starter = new CountingStarter();
        _records.Write(A.Record());
        _server.Current = A.Status();
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_preferences), new FakeClipboard(), window: WindowPorts.None with { Starter = starter });
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Eventually(() => shell.State == ShellState.Normal);

        _records.Remove();
        _clock.Advance(HealthViewModel.RetryEvery);
        await Eventually(() => shell.State == ShellState.NotRunning);

        Assert.Equal((0, StartStage.Idle, "Start Sindri"), (starter.Starts, shell.Start.Stage, shell.Start.Primary));
    }

    [Fact]
    public async Task A_program_that_exits_with_0_is_looked_for_at_once_and_never_shows_a_failure()
    {
        var starter = new CountingStarter();
        var shell = await DownShell(starter);
        _records.Write(A.Record());
        _server.Current = A.Status();

        starter.Exit(0);

        await Eventually(() => shell.State == ShellState.Normal);   // the clock never moves: only the exit made the app look
        Assert.Equal((1, StartStage.Idle), (starter.Starts, shell.Start.Stage));
    }

    [Fact]
    public async Task A_program_that_exits_with_an_error_is_looked_for_at_once_too()
    {
        var starter = new CountingStarter();
        var shell = await DownShell(starter);
        _records.Write(A.Record());
        _server.Current = A.Status();

        starter.Exit(1);

        await Eventually(() => shell.State == ShellState.Normal);   // the clock never moves: only the exit made the app look
    }

    [Fact]
    public async Task A_failed_start_is_read_out_with_its_reason_and_Retry()
    {
        var starter = new CountingStarter { Error = "SND-CLI-002 exec: denied" };
        var shell = await DownShell(starter);

        starter.Exit(1);

        await Eventually(() => shell.Start.Stage == StartStage.DidntStart);
        Assert.Equal("Not running: Sindri didn't start: exec: denied (exit code 1). Retry is on the page.", shell.NotRunningAnnouncement);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Context_opened_around_an_outage_is_read_once_Sindri_is_back(bool beforeTheAppNoticed)
    {
        _records.Write(A.Record());
        _server.Current = A.Status();
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_preferences), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Eventually(() => shell.State == ShellState.Normal);

        if (beforeTheAppNoticed)
        {
            _server.GoDown();
            shell.GoTo(PageId.Context);
        }

        _server.GoDown();
        _records.Remove();
        await Advancing(() => shell.State == ShellState.NotRunning);
        if (!beforeTheAppNoticed)
        {
            shell.GoTo(PageId.Context);
        }

        _server.ComeUp();
        _records.Write(A.Record());
        await Advancing(() => shell.State == ShellState.Normal && shell.Context.Whole.IsReady);
        Assert.False(shell.Context.Whole.IsFailed);
    }

    private async Task<ShellViewModel> DownShell(ISindriStarter starter)
    {
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_preferences), new FakeClipboard(), window: WindowPorts.None with { Starter = starter });
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Eventually(() => shell.Start.Stage == StartStage.Starting);
        return shell;
    }

    private async Task Advancing(Func<bool> condition) => await Eventually(() =>
    {
        if (!condition())
        {
            _clock.Advance(HealthViewModel.RetryEvery);
        }

        return condition();
    });

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)   // 2 s: the follower runs on the thread pool
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    private sealed class CountingStarter : ISindriStarter
    {
        public event EventHandler<SindriExitedEventArgs>? Exited;

        public string? Error { get; init; }

        public void Exit(int code) => Exited?.Invoke(this, new SindriExitedEventArgs(Launch, code));

        public int Starts { get; private set; }

        public int Launch => Starts;

        public string LogPath => "/logs/serve.log";

        public void Release()
        {
        }

        public DateTimeOffset? StartedAt(int pid) => null;

        public bool IsRunning(int pid, DateTimeOffset? startedAt) => false;

        public string? LastError() => Error;

        public Result<SindriStartOutcome> Start()
        {
            Starts++;
            return SindriStartOutcome.Started;
        }
    }
}
