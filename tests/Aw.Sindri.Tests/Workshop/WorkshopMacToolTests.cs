using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: what the runner reads from macOS's ps and lsof, and from Linux's list of open ports.</summary>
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
    public void Lsof_rows_give_the_process_its_name_and_each_address()
    {
        var found = PsWorkshopProcesses.Listening("p123\ncnode\nf21\nn127.0.0.1:4002\nf22\nn[::1]:4002\np124\ncother\nf3\nn*:4002\n");

        Assert.Equal(["'node' (process 123)", "'node' (process 123)", "'other' (process 124)"], found.Select(static l => l.Words()), StringComparer.Ordinal);
        Assert.Equal([IPAddress.Loopback, IPAddress.IPv6Loopback, IPAddress.Any], found.Select(static l => l.Address));
    }

    [Fact]
    public void A_wildcard_listener_owned_by_the_run_resolves_to_loopback_while_a_specific_lan_address_is_refused()
    {
        const string Process = "  123  1  123  501 S  Mon Dec 28 08:00:00 2026  server SINDRI_WORKSHOP_RUN=abc";
        var wildcard = new PsWorkshopProcesses(new FixedTools("p123\ncserver\nn*:4002\n", Process), 501, static _ => [IPAddress.Any]);

        var allowed = new WorkshopPortHolders(wildcard).After(4002, "abc", []);

        Assert.Null(allowed.Problem);
        Assert.Equal(IPAddress.Loopback, allowed.Address);

        var lan = new PsWorkshopProcesses(new FixedTools("p123\ncserver\nn192.168.1.10:4002\n", Process), 501, static _ => [IPAddress.Parse("192.168.1.10"), IPAddress.Loopback]);

        var refused = new WorkshopPortHolders(lan).After(4002, "abc", []);

        Assert.Null(refused.Address);
        Assert.Contains("listens for other computers", refused.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("p123\ncnode\nf21\nn[::1]:4002\n")]
    public void An_open_address_that_lsof_does_not_name_is_one_nobody_can_tell(string? rows)
    {
        var processes = new PsWorkshopProcesses(new FixedTools(rows), 501, static _ => [IPAddress.Loopback]);

        var untold = Assert.Single(processes.Listeners(4002), static l => l.Pids.Count == 0);

        Assert.Equal(IPAddress.Loopback, untold.Address);
        Assert.Contains("can't tell", untold.Words(), StringComparison.Ordinal);
        Assert.Null(new WorkshopPortHolders(processes).After(4002, "abc", []).Address);
    }

    [Fact]
    public void A_port_with_no_open_address_is_free_when_lsof_prints_nothing() =>
        Assert.Empty(new PsWorkshopProcesses(new FixedTools(output: null), 501, static _ => []).Listeners(4002));

    [Fact]
    public void A_list_of_the_system_that_can_not_be_read_is_not_a_free_port() =>
        Assert.Empty(Assert.Single(new PsWorkshopProcesses(new FixedTools(output: null), 501, static _ => null).Listeners(4002)).Pids);

    [Theory]
    [InlineData("0100007F:0FA2", "127.0.0.1")]
    [InlineData("00000000000000000000000001000000:0FA2", "::1")]
    [InlineData("0000000000000000FFFF00000100007F:0FA2", "127.0.0.1")]
    [InlineData("00000000000000000000000000000000:0FA2", "0.0.0.0")]
    public void The_address_of_a_row_of_Linux_is_read(string field, string address) => Assert.Equal(IPAddress.Parse(address), ProcPortListeners.Address(field));

    [Fact]
    public void A_socket_that_closed_before_the_process_scan_is_not_blamed_on_another_user()
    {
        var sockets = new Dictionary<string, IPAddress>(StringComparer.Ordinal)
        {
            ["socket:[100]"] = IPAddress.Loopback,
            ["socket:[200]"] = IPAddress.IPv6Loopback,
            ["socket:[300]"] = IPAddress.Loopback,
        };
        (string Socket, int Pid)[] entries = [("socket:[300]", 42)];
        var holders = entries.ToLookup(static h => h.Socket, static h => h.Pid, StringComparer.Ordinal);
        var stillOpen = new Dictionary<string, IPAddress>(StringComparer.Ordinal)
        {
            ["socket:[200]"] = IPAddress.IPv6Loopback,
        };

        var rechecks = 0;
        var found = ProcPortListeners.Resolve(
            sockets,
            holders,
            () =>
            {
                rechecks++;
                return stillOpen;
            },
            static pid => pid == 42 ? "node" : null);

        Assert.Equal(1, rechecks);
        Assert.Equal(2, found.Count);
        var untold = Assert.Single(found, static l => l.Pids.Count == 0);
        Assert.Equal(IPAddress.IPv6Loopback, untold.Address);
        var owned = Assert.Single(found, static l => l.Pids.Count == 1);
        Assert.Equal((42, "node"), (owned.Pids[0], owned.Name));
    }

    private sealed class FixedTools(string? output, string ps = "") : IMacTools
    {
        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) => tool.EndsWith("lsof", StringComparison.Ordinal) ? output : ps;
    }
}
