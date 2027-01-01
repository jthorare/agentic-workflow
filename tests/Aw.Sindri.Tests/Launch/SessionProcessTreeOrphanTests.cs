using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>What a launch started and no living parent leads to any more, on a made-up process table (issue 6289).</summary>
[Lane(TestLane.Unit)]
public sealed class SessionProcessTreeOrphanTests
{
    private static readonly LaunchId _launch = LaunchId.From("LCH-0123456789abcdef0123456789abcdef");
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public async Task An_orphan_of_the_launch_and_what_is_under_it_are_signalled()
    {
        var processes = Processes([20], new(10, 1, 100), new(20, 1, 101), new(21, 20, 102), new(30, 1, 103));

        _ = await Tree(processes, [10]).End(TimeSpan.Zero);

        Expect.Sequence([10, 20, 21], processes.Signalled);
    }

    [Fact]
    public async Task An_orphan_is_found_when_no_pane_is_left()
    {
        var processes = Processes([20], new SessionProcess(20, 1, 101));

        _ = await Tree(processes, []).End(TimeSpan.Zero);

        Expect.Sequence([20], processes.Signalled);
    }

    [Theory]
    [InlineData("tmux new-session -d -s made-up")]
    [InlineData("/opt/bin/sindri serve")]
    [InlineData("/Applications/Made Up.app/Contents/MacOS/editor")]
    [InlineData("java org.gradle.launcher.daemon.bootstrap.GradleDaemon")]
    [InlineData(null)]
    public async Task What_a_shared_or_unreadable_parent_started_is_left(string? parent)
    {
        // 21 is a shell that shows no environment; 22, under it, shows the launch id
        var processes = Processes([20, 22], new(20, 1, 101), new(21, 20, 102), new(22, 21, 103));
        processes.Commands[20] = parent;
        var tree = Tree(processes, []);

        _ = await tree.End(TimeSpan.Zero);

        Assert.Empty(processes.Sent);
        Assert.Equal(parent is null, tree.Unread > 0);
    }

    [Theory]
    [InlineData(900, "/usr/lib/systemd/systemd --user")]
    [InlineData(1, "/sbin/made-up-init")]
    public async Task An_orphan_is_found_under_the_process_that_took_it(int reaper, string program)
    {
        var processes = Processes([20], new(reaper, 0, 50), new(20, reaper, 101));
        processes.Commands[reaper] = program;

        _ = await Tree(processes, []).End(TimeSpan.Zero);

        Expect.Sequence([20], processes.Signalled);
    }

    [Fact]
    public async Task A_command_under_a_parent_that_cannot_be_seen_is_left()
    {
        var processes = Processes([20], new SessionProcess(20, 700, 101));   // 700 is another user's

        _ = await Tree(processes, []).End(TimeSpan.Zero);

        Assert.Empty(processes.Sent);
    }

    [Fact]
    public async Task The_known_processes_are_signalled_before_the_look_for_orphans()
    {
        var processes = Processes([], new SessionProcess(10, 1, 100));
        var tree = Tree(processes, [10]);
        List<int> sentBefore = [];
        processes.OnEnvironments = () => sentBefore.Add(processes.Sent.Count);

        _ = await tree.End(TimeSpan.Zero);

        Assert.Equal(1, sentBefore[0]);
    }

    [Fact]
    public async Task A_command_that_lost_its_parent_while_the_session_ended_is_signalled()
    {
        var processes = Processes([], new SessionProcess(10, 1, 100));
        var tree = Tree(processes, [10]);
        processes.Rows = [new SessionProcess(20, 1, 101)];   // the pane's program is gone and left a command
        _ = processes.Started.Add(20);
        processes.Commands[20] = "bash made-up.sh";

        processes.EndsOnSignal = true;

        var ending = tree.End(TimeSpan.FromSeconds(9));
        while (!ending.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Expect.True(await ending);
        Expect.Sequence([20], processes.Signalled);
    }

    [Fact]
    public async Task An_environment_that_cannot_be_read_still_ends_the_panes_processes()
    {
        var processes = Processes([20], new(10, 1, 100), new(20, 1, 101));
        processes.EnvironmentsReadable = false;

        var tree = Tree(processes, [10]);

        _ = await tree.End(TimeSpan.Zero);

        Expect.Sequence([10], processes.Signalled);
        Expect.True(tree.OrphansUnknown);
    }

    private FakeSessionProcesses Processes(int[] started, params SessionProcess[] rows)
    {
        var processes = new FakeSessionProcesses(rows, _clock);
        processes.Started.UnionWith(started);
        foreach (var row in rows)
        {
            processes.Commands[row.Pid] = "dotnet build made-up.csproj";
        }

        return processes;
    }

    private SessionProcessTree Tree(FakeSessionProcesses processes, int[] roots)
    {
        var tree = SessionProcessTree.Under(processes, roots, _launch, _clock, CancellationToken.None);
        Assert.NotNull(tree);
        return tree;
    }
}
