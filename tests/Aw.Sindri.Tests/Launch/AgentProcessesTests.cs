using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The agent's process on a made-up process table: which commands it runs, and that only its own process is asked to end (issue 7150).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentProcessesTests : AgentProcessesContract
{
    private readonly FakeSessionProcesses _table = new([new(10, 1, 100), new(11, 10, 101), new(12, 10, 102), new(13, 11, 103), new(20, 1, 104)]) { EndsOnSignal = true };

    public AgentProcessesTests()
    {
        _table.Commands[11] = "/bin/bash -c npm run dev";
        _table.Commands[12] = "node /made/up/mcp-server.js";
        _table.Commands[13] = "node vite";
        _table.Commands[20] = "/bin/bash -c not the agent's";
    }

    protected override IAgentProcesses Processes => new AgentProcesses(_table);

    [Fact]
    public void Only_the_agents_own_process_gets_the_polite_signal()
    {
        Processes.AskToEnd(10, 100, TestContext.Current.CancellationToken);

        Assert.Equal((10, 15), Assert.Single(_table.Sent.Select(static s => (s.Pid, s.Signal))));
    }

    [Fact]
    public void A_table_that_cant_be_read_gives_no_commands_rather_than_none()
    {
        _table.Rows = null;

        Assert.Null(Processes.Commands(10, 100, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("/bin/bash -c source /made/up/snapshot.sh 2>/dev/null || true && shopt -u extglob || true && eval 'npm run dev' < /dev/null && pwd -P >| /tmp/cwd", "npm run dev")]
    [InlineData("/bin/zsh -c source x && eval 'echo '\\''a b'\\'' && sleep 9' < /dev/null", "echo 'a b' && sleep 9")]
    [InlineData("/bin/zsh -c source x && eval 'echo '\"'\"'a b'\"'\"'' < /dev/null", "echo 'a b'")]
    [InlineData("bash -lc cargo build", "cargo build")]
    [InlineData("node /made/up/server.js", null)]
    [InlineData("/bin/bash", null)]
    [InlineData("/bin/sh -c if [ -n \"$AW_SINDRI_LAUNCH\" -a -n \"$AW_SINDRI_HOME\" ]; then cat; fi", null)]
    public void The_command_is_read_out_of_its_shell(string line, string? command) => Assert.Equal(command, AgentShellCommand.Of(line));
}
