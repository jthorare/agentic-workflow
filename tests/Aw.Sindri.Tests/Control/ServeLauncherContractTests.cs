using Aw.Sindri.Tests.Commands;
using Aw.Sindri.Client.Adapters;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Control;

/// <summary>
/// The real launcher over a stub executable (a shell script standing in for 'sindri'), plus what only the real binding
/// has: the log's permissions, the child's own session, and perl's error line when the exec fails.
/// </summary>
[Lane(TestLane.Integration)]
[UnsupportedOSPlatform("windows")]
public sealed class ServeLauncherContractTests : ControlPlaneLauncherContract, IDisposable
{
    private const string Perl = "/usr/bin/perl";
    private const int BackgroundPriority = 4;   // what 'ps -o pri' shows for macOS's background class
    private const int AppPriority = 46;          // and for a process with the application policy
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly TempHome _home = new();

    private string SindriHome => Path.Combine(_home.Path, "home");

    public void Dispose() => _home.Dispose();

    protected override IControlPlaneLauncher ExitingWith(string output) => Over(Stub($"cat <<'EOF'\n{output}\nEOF\nexit 1"));

    [Fact]
    public async Task A_fresh_log_is_created_0600()
    {
        using var child = ExitingWith("hello").Launch().Value;
        await Exited(child);

        Assert.Equal(OwnerFile, File.GetUnixFileMode(child.LogPath));
    }

    [Fact]
    public async Task A_log_left_with_wider_permissions_is_narrowed_to_0600()
    {
        var log = Path.Combine(SindriHome, "logs", "serve.log");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(log)!);   // why: the log path always has a directory
        await File.WriteAllTextAsync(log, "old\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(log, OwnerFile | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        using var child = ExitingWith("hello").Launch().Value;
        await Exited(child);

        Assert.Equal(OwnerFile, File.GetUnixFileMode(log));
    }

    [Fact]
    public async Task An_error_line_from_an_earlier_run_is_not_this_childs()
    {
        var log = Path.Combine(SindriHome, "logs", "serve.log");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(log)!);   // why: the log path always has a directory
        await File.WriteAllTextAsync(log, "SND-LEASE-001 held by host/1 since then (epoch 4)\n", TestContext.Current.CancellationToken);

        using var child = ExitingWith("hello").Launch().Value;
        await Exited(child);

        Assert.Equal("no error line in the log", child.LastError());
    }

    [Fact]
    public void The_child_runs_in_its_own_session()
    {
        Assert.SkipUnless(File.Exists(Perl), "without /usr/bin/perl the child is a plain exec in the caller's session");
        using var child = Over(Stub("exec sleep 5")).Launch().Value;
        try
        {
            WaitFor(() => Ps("comm", child.Pid).EndsWith("sleep", StringComparison.Ordinal));
            var (mine, its) = (Ps("sess", Environment.ProcessId), Ps("sess", child.Pid));
            if (mine != "0" || its != "0")
            {
                Assert.NotEqual(mine, its, StringComparer.Ordinal);
            }
            else
            {
                // macOS's ps reports no session ids; setsid also made the child the leader of a new process group
                Assert.Equal(child.Pid.ToString(CultureInfo.InvariantCulture), Ps("pgid", child.Pid));
                Assert.NotEqual(Ps("pgid", Environment.ProcessId), Ps("pgid", child.Pid), StringComparer.Ordinal);
            }
        }
        finally
        {
            using var running = Process.GetProcessById(child.Pid);
            running.Kill();
        }
    }

    [Fact]
    public void The_child_of_a_background_parent_runs_at_normal_priority()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "the background class that children inherit is macOS's");
        // 'sleep' stands for serve, and the process it starts for serve's own children (Temporal)
        var path = Stub("sleep 60 &\necho \"grandchild $!\"\nwait");
        using var child = new ServeLauncher(Settings.Paths(), path, ["/usr/sbin/taskpolicy", "-b"]).Launch().Value;
        var grandchild = 0;
        try
        {
            WaitFor(() => (grandchild = Grandchild(child.LogPath)) != 0, TimeSpan.FromSeconds(60));

            Assert.Equal(AppPriority, Priority(child.Pid));   // without 'taskpolicy -a' it is 31, and a launchd Background job stays at 4
            Assert.True(Priority(grandchild) > BackgroundPriority, "serve's child is in the background class");
        }
        finally
        {
            using var running = Process.GetProcessById(child.Pid);
            running.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task A_process_in_the_background_class_is_read_as_held_back()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "the background class is macOS's");
        using var child = Process.Start("/usr/sbin/taskpolicy", ["-b", "/bin/sleep", "60"]);
        try
        {
            var launcher = Over("/bin/sleep");
            var held = false;
            for (var waited = 0; waited < 5000 && !held; waited += 20)   // taskpolicy takes a moment to apply before it becomes sleep
            {
                RealTime.Sleep(TimeSpan.FromMilliseconds(20));
                held = await launcher.InBackground(child.Id, TestContext.Current.CancellationToken);
            }

            Assert.True(held, "ps didn't show the background priority");
        }
        finally
        {
            child.Kill();
        }
    }

    [Fact]
    public async Task A_mac_without_taskpolicy_still_starts_serve()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && File.Exists(Perl), "taskpolicy is only put in front on macOS");
        var missing = Path.Combine(_home.Path, "no-taskpolicy");

        using var child = new ServeLauncher(Settings.Paths(), Stub("echo started"), taskPolicy: missing).Launch().Value;
        await Exited(child);

        Assert.Contains("started", await File.ReadAllTextAsync(child.LogPath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_executable_that_cannot_be_spawned_is_the_reason_the_start_reports()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && File.Exists(Perl), "taskpolicy is only put in front on macOS");
        var broken = Path.Combine(_home.Path, "no-interpreter");
        await File.WriteAllTextAsync(broken, "#!/no/such/interpreter\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(broken, OwnerFile | UnixFileMode.UserExecute);

        using var child = Over(broken).Launch().Value;
        await Exited(child);

        Assert.StartsWith("taskpolicy: posix_spawn: ", child.LastError(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_exec_that_fails_leaves_an_error_line_in_the_log()
    {
        Assert.SkipUnless(File.Exists(Perl), "without /usr/bin/perl the exec error is the shell's own text");
        var missing = Path.Combine(_home.Path, "no-such-sindri");

        using var child = Over(missing).Launch().Value;
        await Exited(child);

        Assert.StartsWith($"SND-CLI-002 exec {missing}: ", child.LastError(), StringComparison.Ordinal);
    }

    private SindriSettings Settings => new(SindriHome, Path.Combine(_home.Path, "profile.yaml"));

    private ServeLauncher Over(string executable) => new(Settings.Paths(), executable);

    private static int Priority(int pid) => int.Parse(Ps("pri", pid), CultureInfo.InvariantCulture);

    private static int Grandchild(string log)
    {
        var line = File.Exists(log) ? File.ReadAllLines(log).LastOrDefault(l => l.StartsWith("grandchild ", StringComparison.Ordinal)) : null;
        return line is null ? 0 : int.Parse(line.AsSpan("grandchild ".Length), CultureInfo.InvariantCulture);
    }

    private string Stub(string body)
    {
        var path = Path.Combine(_home.Path, "stub-" + Path.GetRandomFileName());
        return ExecutableScript.Write(path, body + "\n");
    }

    private static string Ps(string field, int pid)
    {
        using var ps = Process.Start(new ProcessStartInfo("/bin/ps", ["-o", field + "=", "-p", pid.ToString(CultureInfo.InvariantCulture)])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!;   // why: Process.Start returns null only for a shell-executed document, never for /bin/ps
        var text = ps.StandardOutput.ReadToEnd().Trim();
        ps.WaitForExit();
        return text;
    }

    private static void WaitFor(Func<bool> condition, TimeSpan? within = null)
    {
        var limit = within ?? TimeSpan.FromSeconds(5);
        for (var waited = 0; !condition(); waited += 20)
        {
            Assert.True(waited < limit.TotalMilliseconds, "the condition didn't hold in time");
            RealTime.Sleep(TimeSpan.FromMilliseconds(20));
        }
    }
}
