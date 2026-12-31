using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The Not running page's start states (first-run spec §4.1, decision 2a; issue 3326).</summary>
[Lane(TestLane.Unit)]
public sealed class SindriStartViewModelTests : IDisposable
{
    private readonly InlineUiContext _ui = new();

    public void Dispose() => _ui.Dispose();

    [Fact]
    public void Begin_starts_sindri_once_and_shows_Starting()
    {
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());

        model.Begin();
        model.Begin();

        Assert.Equal((1, StartStage.Starting, "Starting Sindri…", false), (starter.Starts, model.Stage, model.Message, model.HasPrimary));
    }

    [Fact]
    public void The_plain_page_names_the_page_the_window_is_on()
    {
        var model = new SindriStartViewModel(new FakeStarter(), new FakeTimeProvider());

        model.ShowPage("Projects");

        Assert.Equal("Start it and Projects loads. This takes about 10 seconds.", model.Message);
    }

    [Fact]
    public void Nothing_answering_for_30_s_shows_the_last_error_with_Retry()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Error = "SND-CLI-002 exec /x/sindri: denied" };
        var model = new SindriStartViewModel(starter, clock);
        model.Begin();

        clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal((StartStage.DidntStart, "Sindri didn't start: exec /x/sindri: denied.", "Retry", "/logs/serve.log · sindri serve"), (model.Stage, model.Message, model.Primary, model.Details));
    }

    [Fact]
    public void A_refused_second_serve_shows_Already_starting_without_a_button()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter { Error = "SND-LEASE-001 serve is already running" }, clock);
        model.Begin();

        clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal((StartStage.AlreadyStarting, "Sindri is already starting on this machine.", false), (model.Stage, model.Message, model.HasPrimary));
    }

    [Fact]
    public void A_missing_binary_shows_the_install_text_with_no_button()
    {
        var model = new SindriStartViewModel(new FakeStarter { Outcome = SindriStartOutcome.NotInstalled }, new FakeTimeProvider());

        model.Begin();

        Assert.Equal((StartStage.NotInstalled, "The Sindri program isn't installed next to this app.", "scripts/install-cs.sh --link", false), (model.Stage, model.Message, model.Details, model.HasPrimary));
    }

    [Fact]
    public void Sindri_answering_before_30_s_resets_the_page_and_no_failure_shows_later()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter(), clock);
        model.Begin();

        model.Reset();
        clock.Advance(TimeSpan.FromSeconds(31));

        Assert.Equal((StartStage.Idle, "Start Sindri"), (model.Stage, model.Primary));
    }

    [Fact]
    public void Serve_reached_releases_the_start_so_a_later_Start_launches_again()
    {
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        model.Begin();
        model.Reset();

        model.Start();

        Assert.Equal((2, 1), (starter.Starts, starter.Releases));
    }

    [Fact]
    public void Retry_starts_again_and_the_first_wait_no_longer_fires()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Error = "SND-CLI-002 exec: x" };
        var model = new SindriStartViewModel(starter, clock);
        model.Begin();
        clock.Advance(TimeSpan.FromSeconds(30));

        model.Start();
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal((2, StartStage.Starting), (starter.Starts, model.Stage));
    }

    [Fact]
    public void A_start_that_fails_shows_Didnt_start_with_Retry()
    {
        var model = new SindriStartViewModel(new FakeStarter { Failure = "/bin/sh didn't start" }, new FakeTimeProvider());

        model.Begin();

        Assert.Equal((StartStage.DidntStart, "Sindri didn't start: /bin/sh didn't start.", "Retry"), (model.Stage, model.Message, model.Primary));
    }

    [Fact]
    public void With_no_starter_the_page_keeps_its_terminal_command()
    {
        var model = new SindriStartViewModel(starter: null, new FakeTimeProvider());

        model.Begin();

        Assert.Equal((StartStage.Idle, true, false), (model.Stage, model.ShowsTerminalCommand, model.HasPrimary));
    }

    [Fact]
    public void The_Not_running_line_is_hidden_in_every_start_stage_and_shown_only_when_idle()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter { Error = "SND-CLI-002 exec: x" }, clock);
        var idle = model.HidesNotRunningReason;
        model.Begin();
        var starting = model.HidesNotRunningReason;
        clock.Advance(TimeSpan.FromSeconds(30));
        var didntStart = model.HidesNotRunningReason;
        model.Start();
        var retrying = model.HidesNotRunningReason;

        Assert.Equal((false, true, true, true), (idle, starting, didntStart, retrying));
    }

    [Fact]
    public void A_serve_that_exits_while_starting_shows_Didnt_start_at_once()
    {
        var starter = new FakeStarter { Error = "SND-CLI-002 'sindri serve' exited: SND-API-003 address already in use" };
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        model.Begin();

        starter.Exit();

        Assert.Equal((StartStage.DidntStart, "Sindri didn't start: address already in use (exit code 1).", "Retry"), (model.Stage, model.Message, model.Primary));
    }

    [Fact]
    public void A_serve_refused_as_already_running_that_exits_shows_Already_starting_at_once()
    {
        var starter = new FakeStarter { Error = "SND-LEASE-001 serve is already running" };
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        model.Begin();

        starter.Exit();

        Assert.Equal((StartStage.AlreadyStarting, false), (model.Stage, model.HasPrimary));
    }

    [Fact]
    public void The_Not_running_line_is_hidden_when_a_second_serve_was_refused()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter { Error = "SND-LEASE-001 serve is already running" }, clock);
        model.Begin();
        clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal((StartStage.AlreadyStarting, true), (model.Stage, model.HidesNotRunningReason));
    }

    [Fact]
    public void The_Not_running_line_is_hidden_on_a_broken_install()
    {
        var model = new SindriStartViewModel(new FakeStarter { Outcome = SindriStartOutcome.NotInstalled }, new FakeTimeProvider());
        model.Begin();

        Assert.Equal((StartStage.NotInstalled, true), (model.Stage, model.HidesNotRunningReason));
    }

    [Fact]
    public void A_later_outage_shows_the_button_and_starts_nothing()
    {
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        model.Observe(ShellState.Connecting);
        model.Observe(ShellState.Normal);

        model.Observe(ShellState.NotRunning);

        Assert.Equal((0, StartStage.Idle, "Start Sindri"), (starter.Starts, model.Stage, model.Primary));
    }

    [Fact]
    public void The_first_resolved_state_being_Not_running_starts_Sindri_once()
    {
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        model.Observe(ShellState.Connecting);

        model.Observe(ShellState.NotRunning);
        model.Observe(ShellState.NotRunning);

        Assert.Equal((1, StartStage.Starting), (starter.Starts, model.Stage));
    }

    [Fact]
    public void Only_a_connected_state_releases_the_start()
    {
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        model.Observe(ShellState.NotRunning);

        model.Observe(ShellState.Connecting);
        model.Observe(ShellState.Stale);
        model.Observe(ShellState.Unreadable);
        var before = (starter.Releases, model.Stage);
        model.Observe(ShellState.Normal);

        Assert.Equal(((0, StartStage.Starting), 1), (before, starter.Releases));
    }

    [Fact]
    public void An_exit_of_an_older_launch_changes_nothing()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Error = "SND-CLI-002 exec: x" };
        var model = new SindriStartViewModel(starter, clock);
        model.Begin();
        clock.Advance(TimeSpan.FromSeconds(30));
        model.Start();   // Retry: launch 2

        starter.Exit(launch: 1, code: 1);

        Assert.Equal((StartStage.Starting, 2), (model.Stage, starter.Launch));

        starter.Exit(launch: 2, code: 1);

        Assert.Equal(StartStage.DidntStart, model.Stage);
    }

    [Fact]
    public void An_exit_with_code_0_keeps_waiting_and_fails_only_at_30_s()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, clock);
        model.Begin();

        starter.Exit(code: 0);
        var early = model.Stage;
        clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal((StartStage.Starting, StartStage.DidntStart, "Retry"), (early, model.Stage, model.Primary));
    }

    [Fact]
    public void Already_starting_ends_after_another_30_s_with_the_reason_and_Retry()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter { Error = "SND-LEASE-001 serve is already running" }, clock);
        model.Begin();
        clock.Advance(TimeSpan.FromSeconds(30));

        clock.Advance(TimeSpan.FromSeconds(29));
        var before = model.Stage;
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal((StartStage.AlreadyStarting, StartStage.DidntStart, "Retry"), (before, model.Stage, model.Primary));
        Assert.Equal("Sindri is already starting on this machine, but it didn't answer in 30 s.", model.Message);
    }

    [Fact]
    public void The_line_says_Still_starting_from_15_s_and_counts_from_0_again_after_Retry()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter(), clock);
        model.Begin();

        Seconds(clock, 14);
        var at14 = model.Details;
        Seconds(clock, 1);
        var at15 = model.Details;
        Seconds(clock, 15);
        model.Start();
        var retried = model.Details;
        Seconds(clock, 3);

        Assert.Equal(("Waiting for Sindri · 14 s", "Still starting · 15 s", "Waiting for Sindri · 0 s", "Waiting for Sindri · 3 s"), (at14, at15, retried, model.Details));
    }

    private static void Seconds(FakeTimeProvider clock, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public async Task A_restart_waits_for_the_old_process_to_end_before_it_starts_the_new_one()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Running = true };
        var model = new SindriStartViewModel(starter, clock);

        var restart = model.Restart(() => Task.FromResult<Result<StopAcceptedView>>(new StopAcceptedView(4242, 1, 2)));
        Assert.Equal((0, true, "Restarting Sindri…", false), (starter.Starts, model.IsRestarting, model.Message, model.HasPrimary));
        starter.Running = false;
        clock.Advance(TimeSpan.FromSeconds(1));
        await restart;

        Assert.Equal((1, StartStage.Starting, false, string.Empty), (starter.Starts, model.Stage, model.IsRestarting, model.RestartProblem));
    }

    [Fact]
    public async Task A_refused_restart_says_why_and_starts_nothing()
    {
        var starter = new FakeStarter();
        var model = new SindriStartViewModel(starter, new FakeTimeProvider());
        var refused = new Error("SND-SETUP-009", ErrorKind.Conflict, "1 run is open");

        await model.Restart(() => Task.FromResult<Result<StopAcceptedView>>(refused));

        Assert.Equal((0, "Runs are still open. Restart again when they have ended.", false), (starter.Starts, model.RestartProblem, model.IsRestarting));
    }

    [Fact]
    public async Task An_old_process_that_does_not_end_is_said_on_the_card_and_nothing_starts()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Running = true };
        var model = new SindriStartViewModel(starter, clock);

        var restart = model.Restart(() => Task.FromResult<Result<StopAcceptedView>>(new StopAcceptedView(4242, 1, 2)));
        model.Reset();
        Assert.False(model.HasPrimary);
        clock.Advance(TimeSpan.FromSeconds(31));
        await restart;

        const string Stuck = "The old Sindri still runs (pid 4242), so nothing was started. End it, then press Retry.";
        Assert.Equal((0, StartStage.DidntStart, Stuck, Stuck, "Retry"), (starter.Starts, model.Stage, model.Message, model.RestartProblem, model.Primary));
    }

    [Fact]
    public async Task Retry_while_the_old_process_hangs_keeps_the_command_that_ends_it_and_starts_once_it_has_ended()
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Running = true };
        var clipboard = new FakeClipboard();
        var model = new SindriStartViewModel(starter, clock, clipboard: clipboard);
        var restart = model.Restart(() => Task.FromResult<Result<StopAcceptedView>>(new StopAcceptedView(4242, 1, 2)));
        clock.Advance(TimeSpan.FromSeconds(31));
        await restart;

        model.Start();
        await model.CopyStuck();

        Assert.Equal((0, StartStage.DidntStart, "kill 4242", "Retry", "Copied"), (starter.Starts, model.Stage, model.StuckCommand, model.Primary, model.StuckCopy?.Label));
        starter.Running = false;
        model.Start();
        Assert.Equal((1, StartStage.Starting, false), (starter.Starts, model.Stage, model.IsStuck));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_command_goes_once_its_id_no_longer_names_the_old_process(bool reused)
    {
        var clock = new FakeTimeProvider();
        var starter = new FakeStarter { Running = true };
        var clipboard = new FakeClipboard();
        var model = new SindriStartViewModel(starter, clock, clipboard: clipboard);
        var restart = model.Restart(() => Task.FromResult<Result<StopAcceptedView>>(new StopAcceptedView(4242, 1, 2)));
        clock.Advance(TimeSpan.FromSeconds(31));
        await restart;

        if (reused)
        {
            starter.Started = DateTimeOffset.UnixEpoch.AddHours(1);
        }
        else
        {
            starter.Running = false;
        }

        await model.CopyStuck();

        Assert.Equal((null, string.Empty, "The old Sindri has ended. Press Retry."), (clipboard.Text, model.StuckCommand, model.Message));
    }

    [Fact]
    public async Task No_command_is_offered_when_the_old_process_start_time_cannot_be_read()
    {
        var clock = new FakeTimeProvider();
        var model = new SindriStartViewModel(new FakeStarter { Running = true, Started = null }, clock, clipboard: new FakeClipboard());
        var restart = model.Restart(() => Task.FromResult<Result<StopAcceptedView>>(new StopAcceptedView(4242, 1, 2)));
        clock.Advance(TimeSpan.FromSeconds(31));
        await restart;

        Assert.Equal((StartStage.DidntStart, false, null, "Retry"), (model.Stage, model.IsStuck, model.StuckCopy, model.Primary));
    }

    private sealed class FakeStarter : ISindriStarter
    {
        public event EventHandler<SindriExitedEventArgs>? Exited;

        public int Launch { get; private set; }

        public void Exit(int? launch = null, int code = 1) => Exited?.Invoke(this, new SindriExitedEventArgs(launch ?? Launch, code));

        public int Starts { get; private set; }

        public string? Error { get; init; }

        public string? Failure { get; init; }

        public SindriStartOutcome Outcome { get; init; } = SindriStartOutcome.Started;

        public int Releases { get; private set; }

        public void Release() => Releases++;

        public bool Running { get; set; }

        public DateTimeOffset? Started { get; set; } = DateTimeOffset.UnixEpoch;

        public DateTimeOffset? StartedAt(int pid) => Running ? Started : null;

        public bool IsRunning(int pid, DateTimeOffset? startedAt) => Running && (startedAt is null || startedAt == Started);

        public string LogPath => "/logs/serve.log";

        public string? LastError() => Error;

        public Result<SindriStartOutcome> Start()
        {
            Starts++;
            Launch++;
            return Failure is null ? Outcome : new Error("SND-CLI-002", ErrorKind.Unavailable, Failure);
        }
    }
}
