using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Issue 6437: a launch whose agent started a build with a plain 'heavy' is queued for the build slot too, though no file of the launch says so.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LaunchFileStoreSlotWaitTests : IDisposable
{
    private static readonly DateTimeOffset _since = KnownInstants.Epoch.AddMinutes(-3);

    private readonly string _home = Directory.CreateTempSubdirectory("aw-launchfiles-").FullName;
    private readonly Waits _waits = new();

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private LaunchFileStore Store() => new(new LauncherOptions(_home), seams: null, _waits, new FakeTimeProvider(KnownInstants.Epoch));

    [Fact]
    public void A_job_that_waits_for_a_slot_in_the_launchs_worktree_is_the_launchs_wait()
    {
        var files = Store();
        files.NoteSession(A.FirstLaunchId, "claude-code", "/r/wt");
        _waits.Since["/r/wt"] = _since;

        Assert.Equal(new LaunchLockWait("heavy-job", _since, KnownInstants.Epoch), files.LockWait(A.FirstLaunchId));
    }

    [Fact]
    public void A_job_that_waits_in_another_worktree_is_not_the_launchs_wait()
    {
        var files = Store();
        files.NoteSession(A.FirstLaunchId, "claude-code", "/r/wt");
        _waits.Since["/r/other"] = _since;

        Assert.Null(files.LockWait(A.FirstLaunchId));
    }

    [Fact]
    public void A_launch_with_no_noted_worktree_has_no_wait()
    {
        _waits.Since[string.Empty] = _since;

        Assert.Null(Store().LockWait(A.FirstLaunchId));
    }

    [Fact]
    public void The_launchs_own_wait_file_wins_over_the_slot_wait()
    {
        var files = Store();
        files.NoteSession(A.FirstLaunchId, "claude-code", "/r/wt");
        _waits.Since["/r/wt"] = _since;
        var path = Path.Combine(new LauncherOptions(_home).LaunchesDirectory, LaunchFiles.LockWaitName(A.FirstLaunchId));
        File.WriteAllText(path, "100 qa-stack\n");

        Assert.Equal("qa-stack", files.LockWait(A.FirstLaunchId)?.Lock);
    }

    private sealed class Waits : ISlotWaits
    {
        public Dictionary<string, DateTimeOffset> Since { get; } = new(StringComparer.Ordinal);

        public TimeSpan Waited(string worktree, DateTimeOffset since, DateTimeOffset now) => TimeSpan.Zero;

        public DateTimeOffset? WaitingSince(string worktree) => Since.TryGetValue(worktree, out var since) ? since : null;
    }
}
