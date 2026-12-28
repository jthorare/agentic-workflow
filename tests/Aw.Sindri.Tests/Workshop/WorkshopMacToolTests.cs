using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: what the runner reads from macOS's ps and lsof.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopMacToolTests
{
    [Fact]
    public void Ps_rows_give_the_start_the_group_and_the_mark_of_this_users_live_processes()
    {
        const string Rows = "  10     1    10   501 Ss   Mon Dec 28 08:00:00 2026     node server.js PATH=/usr/bin SINDRI_WORKSHOP_RUN=abc\n"
            + "  11    10    10   501 S    Mon Dec 28 08:00:01 2026     sleep 5\n  12     1    12   502 S    Mon Dec 28 08:00:01 2026     sleep 5\n  13    10    10   501 Z    Mon Dec 28 08:00:01 2026     (sleep)\n";

        var found = PsWorkshopProcesses.Parse(Rows, 501, "abc");

        Assert.Equal([(10, 1, 10, true), (11, 10, 10, false)], found.Select(static p => (p.Pid, p.Parent, p.Group, p.Marked)));
        Assert.Equal(1, found[1].Started - found[0].Started);
    }

    [Fact]
    public void Lsof_rows_give_the_process_and_its_name()
    {
        var found = Assert.Single(PsWorkshopProcesses.Listening("p123\ncnode\nf21\n"));

        Assert.Equal("'node' (process 123)", found.Words());
    }
}
