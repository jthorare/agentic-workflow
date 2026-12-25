using Aw.Kernel.Testing;
using Aw.Sindri.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which processes ending a session signals, on a made-up process table where a signal ends nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionProcessTreeTests
{
    [Fact]
    public async Task Only_descendants_of_the_panes_are_signalled()
    {
        var processes = new FakeProcesses([new(10, 1, 100), new(11, 10, 101), new(12, 11, 102), new(20, 1, 103)]);
        var tree = Tree(processes);

        Assert.False(await tree.End());

        Expect.Sequence([10, 11, 12], processes.Signalled.Distinct().Order());
    }

    [Fact]
    public async Task A_shared_server_and_what_it_started_are_left_but_never_the_panes_own_program()
    {
        var processes = new FakeProcesses([new(10, 1, 100), new(11, 10, 101), new(12, 11, 102), new(13, 10, 103)]);
        processes.Commands[10] = "/made/up/VBCSCompiler";
        processes.Commands[11] = "dotnet exec /made/up/VBCSCompiler.dll -pipename:x";
        var tree = Tree(processes);

        Assert.False(await tree.End());

        Expect.Sequence([10, 13], processes.Signalled.Distinct().Order());
    }

    [Fact]
    public async Task A_reused_process_id_is_never_signalled()
    {
        var processes = new FakeProcesses([new(10, 1, 100)]);
        var tree = Tree(processes);
        processes.Now = new SessionProcess(10, 1, 999);   // another process has the id by the time of the signal

        Assert.False(await tree.End());

        Assert.Empty(processes.Signalled);
    }

    [Fact]
    public async Task A_failed_read_signals_nothing()
    {
        var processes = new FakeProcesses([new(10, 1, 100)]);
        var tree = Tree(processes);
        processes.Rows = null;

        Assert.False(await tree.End());

        Assert.Empty(processes.Signalled);
    }

    private static SessionProcessTree Tree(FakeProcesses processes)
    {
        var tree = SessionProcessTree.Under(processes, [10], CancellationToken.None);
        Assert.NotNull(tree);
        tree.Patience = TimeSpan.Zero;
        return tree;
    }

    private sealed class FakeProcesses(IReadOnlyList<SessionProcess> rows) : ISessionProcesses
    {
        public IReadOnlyList<SessionProcess>? Rows { get; set; } = rows;

        public SessionProcess? Now { get; set; }

        public IList<int> Signalled { get; } = [];

        public IDictionary<int, string> Commands { get; } = new Dictionary<int, string>();

        public IReadOnlyList<SessionProcess>? Table(CancellationToken cancellationToken) => Rows;

        public SessionProcess? One(int pid, CancellationToken cancellationToken) =>
            Now ?? Rows?.Where(row => row.Pid == pid).Select(static row => (SessionProcess?)row).FirstOrDefault();

        public string? CommandLine(int pid, CancellationToken cancellationToken) => Commands.TryGetValue(pid, out var line) ? line : "made-up";

        public void Signal(int pid, int signal) => Signalled.Add(pid);
    }
}
