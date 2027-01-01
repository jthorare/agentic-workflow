using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: a server's port that another program has, before and after the server starts. The other program is the test itself.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopPortTests
{
    private static readonly string _me = string.Create(CultureInfo.InvariantCulture, $"(process {Environment.ProcessId})");

    [Fact]
    public async Task A_port_that_is_taken_before_the_server_starts_says_by_whom_and_the_server_does_not_start()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "needs ::1");
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Command("wait", "sh", "-c", "until [ -e go ]; do sleep 0.05; done"), RunnerRig.Server(first: "open('started', 'w').close()"));
        var port = run.Steps[1].Port ?? 0;
        using var other = new TcpListener(IPAddress.IPv6Loopback, port);
        other.Start();
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "go"), string.Empty, TestContext.Current.CancellationToken);

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal(WorkshopRunState.Failed, over.State);
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"step 'web': its port {port} is taken by '"), over.Detail, StringComparison.Ordinal);
        Assert.EndsWith(_me, over.Detail, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(rig.Worktree, "started")));
    }

    [Fact]
    public async Task Another_program_that_answers_on_the_port_does_not_make_the_server_ready()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server(first: "time.sleep(600)"));
        var port = await Started(runner, run);
        using var other = new AnsweringProgram(port);

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal(WorkshopRunState.Failed, over.State);
        Assert.EndsWith(_me, over.Detail, StringComparison.Ordinal);
        Assert.Empty(rig.Marked(run.Id));
    }

    [Fact]
    public async Task An_answer_of_another_users_program_does_not_make_the_server_ready()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner(processes: new OtherUsersListener(rig.Processes), ready: TimeSpan.FromSeconds(3));
        var run = rig.Start(runner, RunnerRig.Server(first: "time.sleep(600)"));
        using var other = new AnsweringProgram(await Started(runner, run));

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.True(other.Answered > 0);
        Assert.Equal((WorkshopRunState.Failed, WorkshopStepState.Failed), (over.State, over.Steps[0].State));
        Assert.Contains("didn't answer", over.Detail, StringComparison.Ordinal);
        Assert.EndsWith(WorkshopPortView.Unknown, over.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_whose_process_ended_has_failed_whatever_answers_on_its_port()
    {
        await using var rig = new RunnerRig();
        var runner = rig.Runner(processes: new OtherUsersListener(rig.Processes));
        var run = rig.Start(runner, RunnerRig.Server(first: "while not os.path.exists('go'): time.sleep(0.05)\nsys.exit(3)"));
        using var other = new AnsweringProgram(await Started(runner, run));
        var asked = await RunnerRig.Until(runner, run.Id, _ => other.Answered > 2);   // Sindri asks again only while the server isn't ready
        Assert.Equal(WorkshopRunState.Starting, asked.State);
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "go"), string.Empty, TestContext.Current.CancellationToken);

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal((WorkshopRunState.Crashed, WorkshopStepState.Failed, 3), (over.State, over.Steps[0].State, over.Steps[0].ExitCode));
        Assert.Null(over.Url);
    }

    [Fact]
    public async Task Each_look_at_a_ready_run_checks_who_owns_the_port()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "needs ::1");
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server());
        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
        var port = ready.Steps[0].Port ?? 0;
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/"), ready.Url);

        using (var other = new TcpListener(IPAddress.IPv6Loopback, port))
        {
            other.Start();
            var shared = Assert.Single(runner.List());
            Assert.Equal((WorkshopRunState.Starting, WorkshopStepState.Running, null), (shared.State, shared.Steps[0].State, shared.Url));
            Assert.EndsWith(_me, shared.Detail, StringComparison.Ordinal);
        }

        Assert.Equal((WorkshopRunState.Ready, ready.Url, null), (Assert.Single(runner.List()).State, Assert.Single(runner.List()).Url, Assert.Single(runner.List()).Detail));
    }

    [Fact]
    public async Task The_address_is_the_one_the_server_listens_on()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "needs ::1");
        await using var rig = new RunnerRig();
        var runner = rig.Runner();
        var run = rig.Start(runner, RunnerRig.Server(first: "import socket\nhttp.server.HTTPServer.address_family = socket.AF_INET6", address: "::1"));

        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);

        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"http://[::1]:{ready.Steps[0].Port}/"), ready.Url);
    }

    [Fact]
    public async Task A_listener_that_nobody_owns_and_that_is_gone_at_the_next_look_does_not_stop_the_start()
    {
        await using var rig = new RunnerRig();
        var processes = new ShadowListener(rig.Processes, static (_, before) => before == 0);
        var runner = rig.Runner(processes: processes);
        var run = rig.Start(runner, RunnerRig.Server());

        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready, WorkshopRunState.Failed);

        Assert.Equal((WorkshopRunState.Ready, (int?)processes.Ports[0]), (ready.State, ready.Steps[0].Port));
    }

    [Fact]
    public async Task A_picked_port_that_stays_taken_by_nobody_is_left_for_another()
    {
        await using var rig = new RunnerRig();
        var first = 0;
        var processes = new ShadowListener(rig.Processes, (port, before) => port == (before == 0 ? first = port : first));
        var runner = rig.Runner(processes: processes);
        var run = rig.Start(runner, RunnerRig.Server());

        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready, WorkshopRunState.Failed);

        Assert.Equal(WorkshopRunState.Ready, ready.State);
        Assert.Equal(2, processes.Ports.Count);
        Assert.Equal(processes.Ports[1], ready.Steps[0].Port);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{processes.Ports[1]}/"), ready.Url);
    }

    [Fact]
    public async Task After_three_ports_that_stay_taken_the_step_fails_and_the_server_does_not_start()
    {
        await using var rig = new RunnerRig();
        var processes = new ShadowListener(rig.Processes, static (_, _) => true);
        var runner = rig.Runner(processes: processes);
        var run = rig.Start(runner, RunnerRig.Server(first: "open('started', 'w').close()"));

        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal(WorkshopRunState.Failed, over.State);
        Assert.Equal(3, processes.Ports.Count);
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"step 'web': its port {processes.Ports[2]} is taken by a program that Sindri can't tell"), over.Detail, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(rig.Worktree, "started")));
    }

    private static async Task<int> Started(WorkshopRunner runner, WorkshopRun run) =>
        (await RunnerRig.Until(runner, run.Id, static r => r.Steps[0].State == WorkshopStepState.Running)).Steps[0].Port ?? 0;
}
