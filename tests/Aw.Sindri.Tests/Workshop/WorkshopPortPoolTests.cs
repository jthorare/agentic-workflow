using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>
/// Issue 7386: <see cref="WorkshopPortPool"/> picks free loopback ports below the OS ephemeral range without holding a listening socket,
/// so a forked child process between fork and exec never leaves the pool's own probe listening on the port (#6572).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopPortPoolTests
{
    private const int RangeFirst = 11_000;
    private const int RangeEnd = 20_000;

    [Fact]
    public void Take_never_listens_on_the_port_and_stays_below_the_ephemeral_range()
    {
        var pool = new WorkshopPortPool();
        var port = pool.Take();
        try
        {
            Assert.InRange(port, RangeFirst, RangeEnd - 1);
            Assert.Empty(WorkshopAnswers.Open(port) ?? []);

            using var server = new TcpListener(IPAddress.Loopback, port);
            server.Start();
            Assert.Contains(IPAddress.Loopback, WorkshopAnswers.Open(port) ?? []);
        }
        finally
        {
            pool.Return([port]);
        }
    }

    [Fact]
    public void Two_pools_in_the_same_process_do_not_hand_out_the_same_port_until_returned()
    {
        var first = new WorkshopPortPool();
        var second = new WorkshopPortPool();
        var firstPorts = new List<int>();
        var secondPorts = new List<int>();
        try
        {
            for (var i = 0; i < 20; i++)
            {
                firstPorts.Add(first.Take());
                secondPorts.Add(second.Take());
            }

            int[] all = [.. firstPorts, .. secondPorts];
            Assert.Equal(all.Length, all.Distinct().Count());
            Assert.All(all, static p => Assert.InRange(p, RangeFirst, RangeEnd - 1));
        }
        finally
        {
            first.Return(firstPorts);
            second.Return(secondPorts);
        }
    }

    [Fact]
    public async Task Take_and_bind_never_see_the_port_as_taken_while_child_processes_start()
    {
        var program = File.Exists("/usr/bin/true") ? "/usr/bin/true" : "/bin/true";
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task[] spawners = [.. Enumerable.Range(0, 2).Select(_ => Task.Run(() => SpawnLoop(program, stop.Token), CancellationToken.None))];
        try
        {
            var pool = new WorkshopPortPool();
            for (var i = 0; i < 50; i++)
            {
                var port = pool.Take();
                try
                {
                    Assert.Empty(WorkshopAnswers.Open(port) ?? []);
                    if (OperatingSystem.IsLinux())
                    {
                        Assert.Empty(ProcPortListeners.Read(port));
                    }

                    using var server = new TcpListener(IPAddress.Loopback, port);
                    server.Start();
                }
                finally
                {
                    pool.Return([port]);
                }
            }
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(spawners);
        }
    }

    private static void SpawnLoop(string program, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            using var child = Process.Start(new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
            child?.WaitForExit();
        }
    }
}
