using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Tests.SlotWaiting;

/// <summary>Time a step's jobs waited for a build slot does not count against its limit, up to the limit again (#6323).</summary>
[Lane(TestLane.Unit)]
public sealed class SlotWaitsTests
{
    private static readonly DateTimeOffset _start = DateTimeOffset.FromUnixTimeSeconds(1_000_000);

    private static TimeSpan Waited(string[] finished, params (DateTimeOffset, string)[] waiting) =>
        SlotWaits.Waited(finished, waiting, "/r/wt", _start, _start.AddSeconds(1000));

    private static string Line(int since, int until, string folder) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{1_000_000 + since} {1_000_000 + until} {folder}");

    [Fact]
    public void Waits_of_the_worktree_and_of_folders_under_it_are_summed_and_overlaps_count_once() =>
        Assert.Equal(TimeSpan.FromSeconds(300), Waited([Line(0, 100, "/r/wt"), Line(50, 200, "/r/wt/src"), Line(400, 500, "/r/wt")]));

    // heavy.sh adds the pool and the kind of command behind the folder, each after a tab; older lines end with the folder
    [Fact]
    public void A_line_that_names_its_pool_and_command_counts_for_its_folder() =>
        Assert.Equal(TimeSpan.FromSeconds(200), Waited([Line(0, 100, "/r/wt\tbox-wide\tsolution-build"), Line(400, 500, "/r/wt/src\tlight\tproject-build")]));

    [Fact]
    public void Another_folder_a_broken_line_and_time_before_the_step_do_not_count() =>
        Assert.Equal(TimeSpan.FromSeconds(40), Waited([Line(0, 100, "/r/wt2"), "half a li", Line(-100, 40, "/r/wt"), string.Empty]));

    // #6437: the node row of a step says that a job of its worktree waits for a build slot now
    [Fact]
    public void The_oldest_job_that_waits_now_in_the_worktree_says_since_when() =>
        Assert.Equal(_start.AddSeconds(100), SlotWaits.WaitingSince([(_start.AddSeconds(300), "/r/wt"), (_start.AddSeconds(100), "/r/wt/src"), (_start, "/r/wt2")], "/r/wt"));

    [Fact]
    public void A_worktree_with_no_job_that_waits_now_has_no_wait() =>
        Assert.Null(SlotWaits.WaitingSince([(_start, "/r/wt2"), (_start, "/r")], "/r/wt"));

    [Fact]
    public void A_job_that_waits_now_counts_up_to_now() => Assert.Equal(TimeSpan.FromSeconds(100), Waited([], (_start.AddSeconds(900), "/r/wt")));

    [Theory]
    [InlineData(100, 600, 0, 100)]
    [InlineData(100, 600, 100, 0)]
    [InlineData(5000, 600, 0, 600)]
    [InlineData(5000, 600, 600, 0)]
    public void The_clock_gets_back_the_wait_and_at_most_the_limit_again(int waited, int limit, int added, int extra) =>
        Assert.Equal(TimeSpan.FromSeconds(extra), SlotWaits.Extra(TimeSpan.FromSeconds(waited), TimeSpan.FromSeconds(limit), TimeSpan.FromSeconds(added)));

    [Fact]
    public void An_older_heavy_that_writes_no_log_adds_nothing()
    {
        var locks = Directory.CreateTempSubdirectory("aw-slot-waits-").FullName;
        try
        {
            Assert.Equal(TimeSpan.Zero, new SlotWaitFiles(Path.Combine(locks, "none"), new Writers()).Waited("/r/wt", _start, _start.AddSeconds(10)));
        }
        finally
        {
            Directory.Delete(locks, recursive: true);
        }
    }

    [Fact]
    public void The_files_of_a_waiting_job_and_a_finished_wait_are_read()
    {
        var locks = Directory.CreateTempSubdirectory("aw-slot-waits-").FullName;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(locks, "heavy-wait"));
            File.WriteAllText(Path.Combine(locks, "heavy-waited.log"), Line(0, 100, "/r/wt") + "\n");
            File.WriteAllText(Path.Combine(locks, "heavy-wait", "7"), """{"pid":7,"since":"1970-01-12T14:01:40Z","cwd":"/r/wt"}""");
            File.WriteAllText(Path.Combine(locks, "heavy-wait", "8"), "{half");

            Assert.Equal(TimeSpan.FromSeconds(200), new SlotWaitFiles(locks, new Writers()).Waited("/r/wt", _start, _start.AddSeconds(1000)));
        }
        finally
        {
            Directory.Delete(locks, recursive: true);
        }
    }

    // why: a job behind another one of its own session says nothing about the slots the computer shares (#7566)
    [Fact]
    public void The_jobs_that_wait_for_a_shared_slot_are_counted()
    {
        var locks = Directory.CreateTempSubdirectory("aw-slot-waits-").FullName;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(locks, "heavy-wait"));
            foreach (var pool in new[] { "box-wide", "light", "session" })
            {
                File.WriteAllText(Path.Combine(locks, "heavy-wait", pool), $$"""{"pid":7,"lock":"{{pool}}","since":"1970-01-12T14:01:40Z","cwd":"/r/wt"}""");
            }

            Assert.Equal(2, new SlotWaitFiles(locks, new Writers()).WaitingJobs());
        }
        finally
        {
            Directory.Delete(locks, recursive: true);
        }
    }

    // Every writer runs, and started before any wait.
    private sealed class Writers : IProcessProbe
    {
        public LeaseHolder Self() => throw new NotSupportedException();

        public ProcessFacts Facts(int pid) => new(Running: true, DateTimeOffset.UnixEpoch);
    }
}
