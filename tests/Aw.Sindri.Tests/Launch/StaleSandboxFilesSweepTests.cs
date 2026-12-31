using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sandbox;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The start-up sweep removes what a dead launch left of its process group file and its macOS temp folder, and nothing of a live one's (SB-9c).</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class StaleSandboxFilesSweepTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-stalesweep-").FullName;
    private readonly string _tmp = Directory.CreateTempSubdirectory("aw-staletmp-").FullName;

    private static LaunchId Dead => LaunchId.From("LCH-dead0000000000000000000000000000");

    private static LaunchId Alive => LaunchId.From("LCH-a11e0000000000000000000000000000");

    public void Dispose()
    {
        Directory.Delete(_home, recursive: true);
        Directory.Delete(_tmp, recursive: true);
    }

    private string Groups => ProcessGroupFiles.Directory(new LauncherOptions(_home).LaunchDirectory);

    private LaunchFileStore Store(bool mac = true, Func<string, bool>? owned = null) =>
        new(new LauncherOptions(_home), new StaleSweepSeams(mac, _tmp, owned ?? (static _ => true), static pgid => pgid == 500));

    private string TempOf(LaunchId launch) => Path.Combine(_tmp, Path.GetFileName(SandboxPaths.SeatbeltTemp(launch)));

    private string AgentFilesOf(LaunchId launch) => Path.Combine(new LauncherOptions(_home).LaunchDirectory, "areas", launch.Value, "agent-files");

    private string MakeAgentFiles(LaunchId launch)
    {
        var folder = AgentFilesOf(launch);
        _ = Directory.CreateDirectory(folder);
        Directory.SetLastWriteTimeUtc(folder, KnownInstants.Epoch.UtcDateTime);
        return folder;
    }

    private string MakeTemp(LaunchId launch)
    {
        var folder = TempOf(launch);
        _ = Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "scratch"), "x");
        Directory.SetLastWriteTimeUtc(folder, KnownInstants.Epoch.UtcDateTime);   // old by default: the sweep runs an hour after the epoch
        return folder;
    }

    private void Seed(LaunchId launch)
    {
        _ = Directory.CreateDirectory(new LauncherOptions(_home).LaunchesDirectory);
        File.WriteAllText(Path.Combine(new LauncherOptions(_home).LaunchesDirectory, LaunchFiles.CaptureName(launch)), "x\n");
    }

    private static int Sweep(LaunchFileStore store, params LaunchId[] live) =>
        store.SweepStale(KnownInstants.Epoch.AddHours(1), TimeSpan.FromSeconds(60), live.Contains);

    [Fact]
    public void A_dead_groups_file_goes_and_a_live_groups_stays_on_any_os()
    {
        ProcessGroupFiles.WritePgid(Groups, Dead.Value, 600);
        ProcessGroupFiles.WritePgid(Groups, Alive.Value, 500);

        var removed = Sweep(Store(mac: false));

        Assert.Equal(1, removed);
        Assert.Null(ProcessGroupFiles.ReadPgid(Groups, Dead.Value));
        Assert.Equal(500, ProcessGroupFiles.ReadPgid(Groups, Alive.Value));
    }

    [Fact]
    public void A_dead_groups_file_of_a_running_launch_stays()
    {
        ProcessGroupFiles.WritePgid(Groups, Alive.Value, 600);

        _ = Sweep(Store(), Alive);

        Assert.Equal(600, ProcessGroupFiles.ReadPgid(Groups, Alive.Value));
    }

    [Fact]
    public void The_real_current_process_group_reads_as_alive_and_is_kept()
    {
        _ = Directory.CreateDirectory(Groups);
        var file = Path.Combine(Groups, Alive.Value + ".pgid");
        File.WriteAllText(file, Infrastructure.Locks.Libc.OwnGroup().ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n");

        _ = Sweep(new LaunchFileStore(new LauncherOptions(_home), new StaleSweepSeams(Mac: false)));

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void A_stale_temp_folder_goes_and_a_live_launchs_stays()
    {
        Seed(Alive);
        var stale = MakeTemp(Dead);
        var kept = MakeTemp(Alive);

        var removed = Sweep(Store(), Alive);

        Assert.Equal(1, removed);
        Assert.False(Directory.Exists(stale));
        Assert.True(Directory.Exists(kept));
    }

    [Fact]
    public void A_live_launch_with_only_a_session_home_keeps_its_temp_folder()
    {
        var sindriHome = Path.Combine(_home, "sindri");
        _ = Directory.CreateDirectory(Path.Combine(SessionHomePaths.Sessions(sindriHome), Alive.Value));
        var kept = MakeTemp(Alive);
        var stale = MakeTemp(Dead);
        var store = new LaunchFileStore(new LauncherOptions(_home) { SindriHome = sindriHome }, new StaleSweepSeams(Mac: true, TempRoot: _tmp, Owned: static _ => true, Alive: static _ => false));

        _ = Sweep(store, Alive);

        Assert.True(Directory.Exists(kept));
        Assert.False(Directory.Exists(stale));
    }

    [Fact]
    public void A_session_home_without_a_launch_file_or_a_live_row_keeps_its_temp_folder()
    {
        var sindriHome = Path.Combine(_home, "sindri");
        var sessionHome = Path.Combine(SessionHomePaths.Sessions(sindriHome), Alive.Value);
        _ = Directory.CreateDirectory(sessionHome);
        Directory.SetLastWriteTimeUtc(sessionHome, KnownInstants.Epoch.AddHours(1).AddSeconds(-10).UtcDateTime);   // just prepared; nothing is live by the views yet
        var kept = MakeTemp(Alive);
        var store = new LaunchFileStore(new LauncherOptions(_home) { SindriHome = sindriHome }, new StaleSweepSeams(Mac: true, TempRoot: _tmp, Owned: static _ => true, Alive: static _ => false));

        _ = Sweep(store);

        Assert.True(Directory.Exists(sessionHome));
        Assert.True(Directory.Exists(kept));
    }

    [Fact]
    public void An_old_session_home_only_launch_is_listed_and_kept_when_live_and_removed_with_its_folder_when_dead()
    {
        var sindriHome = Path.Combine(_home, "sindri");
        foreach (var launch in new[] { Alive, Dead })
        {
            var sessionHome = Path.Combine(SessionHomePaths.Sessions(sindriHome), launch.Value);
            _ = Directory.CreateDirectory(sessionHome);
            Directory.SetLastWriteTimeUtc(sessionHome, KnownInstants.Epoch.UtcDateTime);
            _ = MakeTemp(launch);
            _ = MakeAgentFiles(launch);
        }

        var store = new LaunchFileStore(new LauncherOptions(_home) { SindriHome = sindriHome }, new StaleSweepSeams(Mac: true, TempRoot: _tmp, Owned: static _ => true, Alive: static _ => false));
        Assert.Equal([Alive, Dead], [.. store.SessionHomeLaunches().Order(Comparer<LaunchId>.Create(static (x, y) => string.CompareOrdinal(x.Value, y.Value)))]);   // Launches() stays files only
        Assert.Empty(store.Launches());

        _ = Sweep(store, Alive);

        Assert.True(Directory.Exists(Path.Combine(SessionHomePaths.Sessions(sindriHome), Alive.Value)) && Directory.Exists(TempOf(Alive)));
        Assert.False(Directory.Exists(Path.Combine(SessionHomePaths.Sessions(sindriHome), Dead.Value)) || Directory.Exists(TempOf(Dead)));
        Assert.True(Directory.Exists(AgentFilesOf(Alive)));
        Assert.False(Directory.Exists(AgentFilesOf(Dead)));
    }

    // #6167: a crash between the release's two deletes leaves the agent's files with no session home to find them by.
    [Fact]
    public void Agent_files_left_without_a_session_home_are_removed_once_old_and_their_launch_is_dead()
    {
        var store = new LaunchFileStore(new LauncherOptions(_home) { SindriHome = Path.Combine(_home, "sindri") }, new StaleSweepSeams(Mac: true, TempRoot: _tmp, Owned: static _ => true, Alive: static _ => false));
        var (live, dead) = (MakeAgentFiles(Alive), MakeAgentFiles(Dead));

        _ = Sweep(store, Alive);

        Assert.True(Directory.Exists(live));
        Assert.False(Directory.Exists(dead));
    }

    // A session home says the launch still has files of its own: SweepSessionHomes keeps a young one, and the agent's files stay with it.
    [Fact]
    public void Old_agent_files_beside_a_session_home_stay_even_when_their_launch_is_not_live()
    {
        var sindriHome = Path.Combine(_home, "sindri");
        var sessionHome = Directory.CreateDirectory(SessionHomePaths.For(sindriHome, Dead)).FullName;
        Directory.SetLastWriteTimeUtc(sessionHome, KnownInstants.Epoch.AddHours(1).AddSeconds(-10).UtcDateTime);
        var files = MakeAgentFiles(Dead);
        var store = new LaunchFileStore(new LauncherOptions(_home) { SindriHome = sindriHome }, new StaleSweepSeams(Mac: true, TempRoot: _tmp, Owned: static _ => true, Alive: static _ => false));

        _ = Sweep(store);

        Assert.True(Directory.Exists(sessionHome));
        Assert.True(Directory.Exists(files));
    }

    [Fact]
    public void Fresh_agent_files_without_a_session_home_stay()
    {
        var fresh = MakeAgentFiles(Dead);
        Directory.SetLastWriteTimeUtc(fresh, KnownInstants.Epoch.AddHours(1).AddSeconds(-10).UtcDateTime);

        _ = Sweep(Store());

        Assert.True(Directory.Exists(fresh));
    }

    [Fact]
    public void A_freshly_prepared_launchs_temp_folder_stays_until_it_is_older_than_the_limit()
    {
        var fresh = MakeTemp(Dead);
        Directory.SetLastWriteTimeUtc(fresh, KnownInstants.Epoch.AddHours(1).AddSeconds(-10).UtcDateTime);

        var removed = Sweep(Store());

        Assert.Equal(0, removed);
        Assert.True(Directory.Exists(fresh));
    }

    [Fact]
    public void Other_names_symlinks_and_folders_of_another_user_are_left_alone()
    {
        var other = Path.Combine(_tmp, "aw-notes");
        var longer = Path.Combine(_tmp, "aw-0123456789");
        var upper = Path.Combine(_tmp, "aw-0123ABCD");
        var target = Path.Combine(_tmp, "elsewhere");
        var link = Path.Combine(_tmp, "aw-0a1b2c3d");
        foreach (var folder in new[] { other, longer, upper, target })
        {
            _ = Directory.CreateDirectory(folder);
        }

        File.WriteAllText(Path.Combine(target, "precious"), "x");
        _ = Directory.CreateSymbolicLink(link, target);
        var foreign = MakeTemp(Dead);

        var removed = Sweep(Store(owned: path => !string.Equals(path, foreign, StringComparison.Ordinal)));

        Assert.Equal(0, removed);
        Assert.True(Directory.Exists(other) && Directory.Exists(longer) && Directory.Exists(upper) && Directory.Exists(foreign));
        Assert.True(File.Exists(Path.Combine(target, "precious")));
        Assert.NotNull(new DirectoryInfo(link).LinkTarget);
    }

    [Fact]
    public void Temp_folders_are_not_touched_off_macOS()
    {
        var folder = MakeTemp(Dead);

        _ = Sweep(Store(mac: false));

        Assert.True(Directory.Exists(folder));
    }
}
