using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Lease;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Tests.SlotWaiting;

/// <summary>A wait file counts only while the 'heavy' that wrote it lives: one that got SIGKILL leaves its file behind (#6323).</summary>
[Lane(TestLane.Integration)]
public sealed class SlotWaitFilesTests
{
    [Fact]
    public async Task A_killed_waiter_s_file_stops_counting()
    {
        var locks = Directory.CreateTempSubdirectory("slot-waits-");
        using var waiter = Process.Start("sleep", "60");
        try
        {
            var since = RealTime.NowOffset;
            var file = Path.Combine(locks.CreateSubdirectory("heavy-wait").FullName, waiter.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await File.WriteAllTextAsync(file, Json(waiter.Id, since), TestContext.Current.CancellationToken);
            var waits = new SlotWaitFiles(locks.FullName, new PosixProcessProbe());
            var alive = waits.Waited("/r/wt", since.AddMinutes(-1), since.AddMinutes(5));

            waiter.Kill();   // SIGKILL, to the process this test started
            await waiter.WaitForExitAsync(TestContext.Current.CancellationToken);
            var killed = waits.Waited("/r/wt", since.AddMinutes(-1), since.AddMinutes(5));

            Assert.InRange(alive, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
            Assert.Equal(TimeSpan.Zero, killed);
        }
        finally
        {
            if (!waiter.HasExited)
            {
                waiter.Kill();
            }

            locks.Delete(recursive: true);
        }
    }

    // why: a pid is used again; the new process started after the wait did, so the file is not its own
    [Fact]
    public async Task A_file_whose_pid_a_later_process_took_does_not_count()
    {
        var locks = Directory.CreateTempSubdirectory("slot-waits-");
        using var later = Process.Start("sleep", "60");
        try
        {
            var since = RealTime.NowOffset.AddHours(-1);
            var file = Path.Combine(locks.CreateSubdirectory("heavy-wait").FullName, "1");
            await File.WriteAllTextAsync(file, Json(later.Id, since), TestContext.Current.CancellationToken);

            Assert.Equal(TimeSpan.Zero, new SlotWaitFiles(locks.FullName, new PosixProcessProbe()).Waited("/r/wt", since, since.AddMinutes(5)));
        }
        finally
        {
            later.Kill();
            locks.Delete(recursive: true);
        }
    }

    private static string Json(int pid, DateTimeOffset since) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $$"""{"pid":{{pid}},"since":"{{since.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'}}","cwd":"/r/wt"}""");
}
