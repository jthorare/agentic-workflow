using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which processes ending a session signals, and when, on a made-up process table and a fake clock.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionProcessTreeTests
{
    private const int SigKill = 9;
    private static readonly TimeSpan _full = TimeSpan.FromSeconds(9);
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public async Task Only_descendants_of_the_panes_are_signalled()
    {
        var processes = Processes(new(10, 1, 100), new(11, 10, 101), new(12, 11, 102), new(20, 1, 103));
        var tree = Tree(processes);

        Assert.False(await tree.End(TimeSpan.Zero));

        Expect.Sequence([10, 11, 12], processes.Signalled);
    }

    [Fact]
    public async Task A_shared_server_and_what_it_started_are_left_but_never_the_panes_own_program()
    {
        var processes = Processes(new(10, 1, 100), new(11, 10, 101), new(12, 11, 102), new(13, 10, 103));
        processes.Commands[10] = "/made/up/VBCSCompiler";
        processes.Commands[11] = "dotnet exec /made/up/VBCSCompiler.dll -pipename:x";
        var tree = Tree(processes);

        Assert.False(await tree.End(TimeSpan.Zero));

        Expect.Sequence([10, 13], processes.Signalled);
    }

    [Fact]
    public async Task Sindri_itself_is_never_signalled()
    {
        var processes = Processes(new(10, 1, 100), new(Environment.ProcessId, 10, 101));
        var tree = Tree(processes);

        Assert.False(await tree.End(TimeSpan.Zero));

        Expect.Sequence([10], processes.Signalled);
    }

    [Fact]
    public async Task A_reused_process_id_is_never_signalled()
    {
        var processes = Processes(new SessionProcess(10, 1, 100));
        var tree = Tree(processes);
        processes.Now = new SessionProcess(10, 1, 999);   // another process has the id by the time of the signal

        Assert.False(await tree.End(TimeSpan.Zero));

        Assert.Empty(processes.Sent);
    }

    [Fact]
    public async Task A_failed_read_signals_nothing()
    {
        var processes = Processes(new SessionProcess(10, 1, 100));
        var tree = Tree(processes);
        processes.Rows = null;

        Assert.False(await tree.End(TimeSpan.Zero));

        Assert.Empty(processes.Sent);
    }

    [Fact]
    public async Task A_process_whose_command_line_cannot_be_read_is_counted_and_not_signalled()
    {
        var processes = Processes(new(10, 1, 100), new(11, 10, 101));
        processes.Commands[11] = null;
        var tree = Tree(processes);

        _ = await tree.End(TimeSpan.Zero);

        Expect.Sequence([10], processes.Signalled);
        Assert.Equal(1, tree.Unread);
    }

    [Fact]
    public async Task A_command_line_that_could_not_be_read_is_asked_for_again()
    {
        var processes = Processes(new(10, 1, 100), new(11, 10, 101));
        processes.Commands[11] = null;
        var tree = Tree(processes);
        _ = processes.Commands.Remove(11);

        _ = await Ended(tree.End(_full));

        Expect.Sequence([10, 11], processes.Signalled);
        Assert.Equal(0, tree.Unread);
    }

    [Fact]
    public async Task The_panes_program_is_killed_after_the_rest_and_after_the_wraps_own_time()
    {
        var processes = Processes(new(10, 1, 100), new(11, 10, 101));
        var tree = Tree(processes);
        var from = _clock.GetUtcNow();

        _ = await Ended(tree.End(_full));

        Assert.True(FirstKill(processes, 11) - from < TimeSpan.FromSeconds(8));
        Assert.True(FirstKill(processes, 10) - from >= TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task A_short_deadline_shortens_the_waits()
    {
        var processes = Processes(new SessionProcess(10, 1, 100));
        var tree = Tree(processes);
        var from = _clock.GetUtcNow();

        _ = await Ended(tree.End(TimeSpan.FromSeconds(4.5)));

        Assert.True(FirstKill(processes, 10) - from < TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task Slow_table_reads_still_deliver_SIGKILL_to_a_process_that_ignores_SIGTERM()
    {
        var processes = Processes(new(10, 1, 100), new(11, 10, 101));
        var tree = Tree(processes);
        processes.EndsOnSignal = true;
        processes.IgnoresSignal = 15;
        processes.ReadDuration = TimeSpan.FromSeconds(2.5);

        Expect.True(await Ended(tree.End(_full)));
        Assert.Contains(processes.Sent, static sent => sent is { Pid: 11, Signal: SigKill });
    }

    private static DateTimeOffset FirstKill(FakeSessionProcesses processes, int pid) =>
        processes.Sent.First(sent => sent.Pid == pid && sent.Signal == SigKill).At;

    private FakeSessionProcesses Processes(params SessionProcess[] rows) => new(rows, _clock);

    private SessionProcessTree Tree(FakeSessionProcesses processes)
    {
        var tree = SessionProcessTree.Under(processes, [10], launch: null, _clock, CancellationToken.None);
        Assert.NotNull(tree);
        return tree;
    }

    private async Task<bool> Ended(Task<bool> ending)
    {
        while (!ending.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        return await ending;
    }
}
