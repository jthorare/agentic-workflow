using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: what a run starts, what it shows, and that ending it leaves nothing behind and touches nothing else. Real processes.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopRunnerTests
{
    private const string Hidden = "not-for-the-screen-1234";

    [Fact]
    public async Task Stop_ends_the_step_its_children_and_a_child_in_a_session_of_its_own_and_nothing_else()
    {
        await using var rig = new RunnerRig();
        using var bystander = Process.Start("sleep", "600");
        try
        {
            var runner = rig.Runner();
            var run = rig.Start(runner, RunnerRig.Server(first: "import subprocess; subprocess.Popen(['sleep', '601']); subprocess.Popen(['sleep', '602'], start_new_session=True)"));
            _ = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
            if (OperatingSystem.IsMacOS())
            {
                Assert.NotEmpty(rig.Marked(run.Id));
            }
            else
            {
                Assert.Equal(3, rig.Marked(run.Id).Count);
            }

            var ended = (await runner.Stop(run.Id, TestContext.Current.CancellationToken)).Value;

            Assert.Equal((WorkshopRunState.Stopped, WorkshopStepState.Stopped), (ended.State, ended.Steps[0].State));
            Assert.Empty(rig.Marked(run.Id));
            Assert.Empty(Directory.EnumerateFiles(rig.Records));
            Assert.False(bystander.HasExited);
        }
        finally
        {
            bystander.Kill();
        }
    }

    [Fact]
    public async Task A_child_that_dropped_its_environment_and_ignores_SIGTERM_ends_too()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server(first: "import subprocess; print(subprocess.Popen(['env', '-i', '/usr/bin/python3', '-c', 'import signal, time; signal.signal(signal.SIGTERM, signal.SIG_IGN); time.sleep(600)']).pid, flush=True); time.sleep(0.5)"));
        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
        var child = int.Parse(ready.Steps[0].Lines[0], CultureInfo.InvariantCulture);
        _ = Assert.NotNull(rig.Processes.Started(child));

        _ = (await runner.Stop(run.Id, TestContext.Current.CancellationToken)).Value;

        Assert.Null(rig.Processes.Started(child));
    }

    [Fact]
    public async Task A_server_that_ends_by_itself_stops_the_whole_run_and_shows_its_last_lines()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server("api"), RunnerRig.Server(first: "import threading; threading.Timer(1.5, lambda: (print('out of memory', flush=True), os._exit(3))).start()"));

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal((WorkshopRunState.Crashed, "the server 'web' ended by itself with 3"), (over.State, over.Detail));
        Assert.Equal([WorkshopStepState.Stopped, WorkshopStepState.Failed], over.Steps.Select(static s => s.State));
        Assert.Contains("out of memory", over.Steps[1].Lines, StringComparer.Ordinal);
        Assert.Empty(rig.Marked(run.Id));
    }

    [Fact]
    public async Task A_command_that_fails_ends_the_run_before_the_next_step()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Command("build", "sh", "-c", "echo broken; exit 4"), RunnerRig.Server());

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal((WorkshopRunState.Failed, "step 'build': it ended with 4"), (over.State, over.Detail));
        Assert.Equal((4, "broken"), (over.Steps[0].ExitCode, over.Steps[0].Lines[0]));
        Assert.Equal((WorkshopStepState.Stopped, 0), (over.Steps[1].State, over.Steps[1].Lines.Count));
    }

    [Fact]
    public async Task A_step_gets_no_variable_of_Sindri_but_its_own_settings_and_port()
    {
        await using var rig = new RunnerRig();
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "app.settings"), "MODE=x\n", TestContext.Current.CancellationToken);
        var runner = rig.Runner(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin",
            ["SOME_SIGN_IN"] = Hidden,
            ["AW_SINDRI_HOME"] = "/work/sindri-home",
            ["CLAUDECODE"] = "1",
        });
        var run = rig.Start(runner, RunnerRig.Server(first: "print(','.join(sorted(k for k in os.environ if not k.startswith('LC_'))), flush=True)", settings: "app.settings"));

        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
        var keys = OperatingSystem.IsMacOS()
            ? string.Join(',', ready.Steps[0].Lines[0].Split(',').Where(static k => !new HashSet<string>(StringComparer.Ordinal) { "CPATH", "LIBRARY_PATH", "MANPATH", "SDKROOT", "__CF_USER_TEXT_ENCODING" }.Contains(k)))
            : ready.Steps[0].Lines[0];

        Assert.Equal("DOTNET_CLI_USE_MSBUILD_SERVER,HOST,MODE,MSBUILDDISABLENODEREUSE,PATH,PORT,SINDRI_WORKSHOP_RUN,STEP_WEB_PORT,UseSharedCompilation", keys);
    }

    [Fact]
    public async Task The_lines_show_no_value_of_the_settings_and_no_known_kind_of_secret()
    {
        await using var rig = new RunnerRig();
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "app.settings"), "DB_PLACE='" + Hidden + "'\n", TestContext.Current.CancellationToken);
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server(first: "print('place ' + os.environ['DB_PLACE'] + ' and ghp_' + 'a' * 36, flush=True)", settings: "app.settings"));

        var line = (await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready)).Steps[0].Lines[0];

        Assert.StartsWith("place [setting] and ", line, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('a', 36), line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_other_computers_can_reach_is_ended()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server(address: "0.0.0.0"));

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal(WorkshopRunState.Failed, over.State);
        Assert.Contains("listens for other computers", over.Detail, StringComparison.Ordinal);
        Assert.Empty(rig.Marked(run.Id));
    }

    [Fact]
    public async Task The_next_start_after_a_crash_ends_what_was_left_and_no_program_that_got_a_recorded_id()
    {
        await using var rig = new RunnerRig();
        using var bystander = Process.Start("sleep", "600");
        try
        {
            var crashed = rig.Runner();
            var run = rig.Start(crashed, RunnerRig.Server(first: "import subprocess; subprocess.Popen(['sleep', '603'], start_new_session=True)"));
            _ = await RunnerRig.Until(crashed, run.Id, WorkshopRunState.Ready);
            var file = Path.Combine(rig.Records, run.Id.Value + ".json");
            var record = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);

            // the record also names the bystander's id with another start: an id the system gave out again
            var reused = record.Replace("\"processes\":[", string.Create(CultureInfo.InvariantCulture, $"\"processes\":[{{\"pid\":{bystander.Id},\"started\":1}},"), StringComparison.Ordinal);
            Assert.NotEqual(record, reused, StringComparer.Ordinal);
            await File.WriteAllTextAsync(file, reused, TestContext.Current.CancellationToken);

            var next = rig.Runner();
            Assert.Equal(0, await next.Recover(TestContext.Current.CancellationToken));

            var shown = Assert.Single(next.List());
            Assert.Equal((run.Id, rig.Worktree, WorkshopRunState.Crashed, "Sindri itself ended while the app ran"), (shown.Id, shown.Worktree, shown.State, shown.Detail));

            Assert.Empty(rig.Marked(run.Id));
            Assert.Empty(Directory.EnumerateFiles(rig.Records));
            Assert.False(bystander.HasExited);
        }
        finally
        {
            bystander.Kill();
        }
    }

    [Fact]
    public async Task When_Sindri_stops_the_runs_end_and_no_new_one_starts()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server());
        _ = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);

        await runner.StopAll(TestContext.Current.CancellationToken);

        Assert.Empty(rig.Marked(run.Id));
        Assert.Equal(SindriErrors.WorkshopNotStarted.Code, runner.Start(rig.Approved(RunnerRig.Server())).Error.Code);
    }

    [Fact]
    public async Task A_second_start_in_the_same_worktree_is_refused_until_the_first_has_ended()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var approved = rig.Approved(RunnerRig.Server());
        var first = runner.Start(approved).Value;

        Assert.Equal(SindriErrors.WorkshopAlreadyRuns.Code, runner.Start(approved).Error.Code);

        _ = (await runner.Stop(first.Id, TestContext.Current.CancellationToken)).Value;
        Assert.True(runner.Start(approved).IsSuccess);
    }

    [Fact]
    public async Task A_word_that_looks_like_a_shell_line_is_never_given_to_a_shell()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Command("build", "touch made; true"), RunnerRig.Server());

        Assert.Equal(WorkshopRunState.Failed, (await RunnerRig.Over(runner, run.Id)).State);
        Assert.False(File.Exists(Path.Combine(rig.Worktree, "made")));
    }

    [Fact]
    public async Task A_folder_that_leads_out_of_the_repo_by_the_time_its_step_starts_is_refused()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Command("link", "ln", "-s", rig.Outside, "sub"), RunnerRig.Command("build", "touch", "made") with { Dir = "sub" }, RunnerRig.Server());

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal((WorkshopRunState.Failed, "step 'build': its folder leads out of the repo"), (over.State, over.Detail));
        Assert.False(File.Exists(Path.Combine(rig.Outside, "made")));
    }

    [Fact]
    public async Task A_server_gets_the_settings_a_person_approved_also_when_the_file_changes_after_the_start()
    {
        await using var rig = new RunnerRig();
        var file = Path.Combine(rig.Worktree, "app.settings");
        await File.WriteAllTextAsync(file, "MODE=first", TestContext.Current.CancellationToken);
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Command("change", "sh", "-c", "echo MODE=second > app.settings"), RunnerRig.Server(first: "print(len(os.environ['MODE']), flush=True)", settings: "app.settings"));

        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);

        Assert.Equal("5", ready.Steps[1].Lines[0]);
        Assert.Equal("MODE=second\n", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_step_whose_settings_file_is_not_there_fails_and_says_so()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server(settings: "app.settings"));

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal((WorkshopRunState.Failed, "step 'web': its settings file app.settings isn't there"), (over.State, over.Detail));
    }

    [Fact]
    public async Task A_ready_path_that_answers_with_an_error_says_what_it_answered()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner(ready: TimeSpan.FromSeconds(3));
        var run = rig.Start(runner, RunnerRig.Server() with { Ready = "/missing" });

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal(WorkshopRunState.Failed, over.State);
        Assert.Contains("still answers with 404", over.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_output_of_every_step_is_cleaned_from_the_first_one_on()
    {
        await using var rig = new RunnerRig();
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "app.settings"), "DB_PLACE=" + Hidden + "\n", TestContext.Current.CancellationToken);
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Command("print", "cat", "app.settings"), RunnerRig.Server(first: "time.sleep(600)", settings: "app.settings"));

        var printed = await RunnerRig.Until(runner, run.Id, static r => r.Steps[0].Lines.Count > 0);

        Assert.Equal("DB_PLACE=[setting]", printed.Steps[0].Lines[0]);
    }

    [Fact]
    public async Task A_run_that_can_not_be_ended_stays_listed_and_is_stopped_later()
    {
        await using var rig = new RunnerRig();
        var processes = new DeafProcesses(rig.Processes) { Deaf = true };
        var runner = rig.Runner(processes: processes, giveUp: TimeSpan.FromMilliseconds(300));
        var run = rig.Start(runner, RunnerRig.Server());
        try
        {
            _ = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);

            var left = (await runner.Stop(run.Id, TestContext.Current.CancellationToken)).Value;

            Assert.Equal((WorkshopRunState.StillRunning, "Sindri couldn't end everything it started", null), (left.State, left.Detail, left.EndedAt));
            Assert.Equal(WorkshopRunState.StillRunning, Assert.Single(runner.List()).State);
            var refused = runner.Start(rig.Approved(RunnerRig.Server())).Error;
            Assert.Equal(SindriErrors.WorkshopAlreadyRuns.Code, refused.Code);
            Assert.Contains("still running", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            processes.Deaf = false;
            _ = await runner.Stop(run.Id, CancellationToken.None);
        }

        Assert.Equal(WorkshopRunState.Stopped, Assert.Single(runner.List()).State);
        Assert.Empty(rig.Marked(run.Id));
        Assert.True(runner.Start(rig.Approved(RunnerRig.Server())).IsSuccess);
    }
}
