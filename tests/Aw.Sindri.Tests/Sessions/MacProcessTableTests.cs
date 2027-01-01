using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The macOS process table runs ps with tdev= and preserves terminal presence and distinctness.</summary>
[Lane(TestLane.Unit)]
public sealed class MacProcessTableTests
{
    [Fact]
    public void Read_runs_ps_with_tdev_and_maps_major_minor_terminals()
    {
        var output = string.Join('\n', [
            "  101     1   501 Ss   ??   Wed Oct 21 15:15:58 2026 /bin/zsh",
            "  102     1   501 S+   16/0 Wed Oct 21 15:15:58 2026 claude",
            "  103     1   501 S+   16/1 Wed Oct 21 15:15:58 2026 claude",
            "  104     1   501 S+   15/0 Wed Oct 21 15:15:58 2026 codex",
        ]);
        var tools = new RecordedMacTools { Ps = output };
        var table = new MacProcessTable(tools, new PlantedMacArguments(), ownUid: 501, new FakeTimeProvider(KnownInstants.Epoch));

        var rows = table.Read(TestContext.Current.CancellationToken).Value.ToDictionary(static p => p.Pid);

        var psCall = Assert.Single(tools.Calls);
        Assert.Equal("/bin/ps -axww -o pid=,ppid=,uid=,stat=,tdev=,lstart=,comm=", psCall);
        Assert.Equal(0, rows[101].Tty);
        Assert.True(rows[102].Tty > 0);
        Assert.True(rows[103].Tty > 0);
        Assert.True(rows[104].Tty > 0);
        int[] terminals = [rows[102].Tty, rows[103].Tty, rows[104].Tty];
        Assert.Equal(terminals.Length, terminals.Distinct().Count());
        Assert.Equal(new DateTimeOffset(2026, 10, 21, 15, 15, 58, TimeSpan.Zero), rows[102].StartedAt);   // a launch's state file is told from an earlier run's by it (#7564)
    }
}
