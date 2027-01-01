using System.Diagnostics;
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
    public async Task A_child_can_serve_but_an_unidentified_proxy_hides_the_url_until_it_leaves()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "needs ::1");
        await using var rig = new RunnerRig();
        var processes = new OtherUsersListener(rig.Processes);
        var runner = rig.Runner(processes: processes, watch: _often);
        const string Child = "import subprocess; sys.exit(subprocess.call([sys.executable, '-m', 'http.server', sys.argv[1], '--bind', '127.0.0.1'], env={}, start_new_session=True))";
        var run = rig.Start(runner, RunnerRig.Server(first: Child));
        var ready = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);

        using (var proxy = new TcpListener(IPAddress.IPv6Loopback, ready.Steps[0].Port ?? 0))
        {
            proxy.Start();
            var watch = Stopwatch.StartNew();
            while (processes.Hidden < 3)
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "the watch stopped checking the unidentified listener");
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            var hidden = Assert.Single(runner.List());
            Assert.Equal((WorkshopRunState.Starting, null), (hidden.State, hidden.Url));
        }

        var back = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
        Assert.Equal(ready.Url, back.Url);
    }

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

        var back = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
        Assert.Equal((ready.Url, null), (back.Url, back.Detail));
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
    public async Task A_ready_run_ends_when_another_program_gets_its_port_without_anybody_looking()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "needs ::1");
        await using var rig = new RunnerRig();
        var runner = rig.Runner(watch: _often);
        var run = rig.Start(runner, RunnerRig.Server());
        var port = (await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready)).Steps[0].Port ?? 0;
        using var other = new TcpListener(IPAddress.IPv6Loopback, port);
        other.Start();

        await Gone(rig, run.Id);
        var over = await RunnerRig.Over(runner, run.Id);

        Assert.Equal((WorkshopRunState.Failed, WorkshopStepState.Failed), (over.State, over.Steps[0].State));
        Assert.EndsWith(_me, over.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ready_server_that_also_binds_wildcard_ipv6_stays_ready()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "needs ::1");
        await using var rig = new RunnerRig();
        var runner = rig.Runner(watch: _often);
        var run = rig.Start(runner, RunnerRig.Server(first: OpensLater));
        _ = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);
        await File.WriteAllTextAsync(Path.Combine(rig.Worktree, "go"), string.Empty, TestContext.Current.CancellationToken);

        await Task.Delay(TimeSpan.FromMilliseconds(400), TestContext.Current.CancellationToken);
        var current = Assert.Single(runner.List());

        Assert.Equal(WorkshopRunState.Ready, current.State);
        Assert.NotNull(current.Url);
        Assert.StartsWith("http://127.0.0.1:", current.Url, StringComparison.Ordinal);
        _ = await runner.Stop(run.Id, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task One_odd_look_at_the_port_does_not_end_a_ready_run()
    {
        await using var rig = new RunnerRig();
        var processes = new OddOnce(rig.Processes);
        var runner = rig.Runner(processes: processes, watch: _often);
        var run = rig.Start(runner, RunnerRig.Server());
        _ = await RunnerRig.Until(runner, run.Id, WorkshopRunState.Ready);

        processes.Arm();
        var watch = Stopwatch.StartNew();
        while (processes.LooksAfter < 3)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "nobody looks at the port of a ready run");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.Equal(WorkshopRunState.Ready, Assert.Single(runner.List()).State);
    }

    // a second listener of the same program on the same port, for every address of the other family
    private const string OpensLater =
        "import socket, threading\n" +
        "def wide():\n" +
        "    while not os.path.exists('go'): time.sleep(0.05)\n" +
        "    s = socket.socket(socket.AF_INET6)\n" +
        "    s.setsockopt(socket.IPPROTO_IPV6, socket.IPV6_V6ONLY, 1)\n" +
        "    s.bind(('::', int(sys.argv[1])))\n" +
        "    s.listen()\n" +
        "    time.sleep(600)\n" +
        "threading.Thread(target=wide, daemon=True).start()\n";

    private static readonly TimeSpan _often = TimeSpan.FromMilliseconds(100);

    // without asking the runner: a look through it checks the port too
    private static async Task Gone(RunnerRig rig, WorkshopRunId id)
    {
        var watch = Stopwatch.StartNew();
        while (File.Exists(Path.Combine(rig.Records, id.Value + ".json")))
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "the run still has a record");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private static async Task<int> Started(WorkshopRunner runner, WorkshopRun run) =>
        (await RunnerRig.Until(runner, run.Id, static r => r.Steps[0].State == WorkshopStepState.Running)).Steps[0].Port ?? 0;
}
