using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Host.Commands.SessionWrap;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.SessionWrap;

/// <summary>The real child process of 'session wrap': a short-lived /bin/sh on a bounded wait, disposed (and killed by its own handle) at the end of each test.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class ProcessChildLauncherTests
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(20);

    private static Dictionary<string, string> Env(params (string Key, string Value)[] pairs) => pairs.ToDictionary(static p => p.Key, static p => p.Value, StringComparer.Ordinal);

    [Fact]
    public async Task The_childs_exit_code_comes_back()
    {
        var started = new ProcessChildLauncher().Start(["/bin/sh", "-c", "exit 7"], Env());
        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        using var child = started.Value;

        var code = await child.Exited.WaitAsync(_deadline, TimeProvider.System, TestContext.Current.CancellationToken);

        Expect.Equal(7, code);
    }

    [Fact]
    public async Task The_child_sees_the_variables_wrap_sets_on_top_of_the_inherited_ones()
    {
        var started = new ProcessChildLauncher().Start(["/bin/sh", "-c", "test \"$AW_SINDRI_CHILD\" = 1 && test -n \"$PATH\" && exit 3; exit 4"], Env(("AW_SINDRI_CHILD", "1")));
        using var child = started.Value;

        var code = await child.Exited.WaitAsync(_deadline, TimeProvider.System, TestContext.Current.CancellationToken);

        Expect.Equal(3, code);
    }

    [Fact]
    public void A_command_that_cannot_start_is_an_error_not_a_throw()
    {
        var started = new ProcessChildLauncher().Start(["/no/such/agent-cli"], Env());

        Expect.True(started.IsError);
    }

    [Fact]
    public async Task Disposing_a_running_child_kills_it()
    {
        var started = new ProcessChildLauncher().Start(["/bin/sh", "-c", "sleep 60"], Env());
        var child = started.Value;

        child.Dispose();

        var code = await child.Exited.WaitAsync(_deadline, TimeProvider.System, TestContext.Current.CancellationToken);
        Expect.True(code != 0);
    }

    // why: the lease ends its agent with this dispose, so it must take the agent's own children along and nothing else
    [Fact]
    public async Task Disposing_ends_a_child_that_ignores_TERM_and_its_children_and_no_other_process()
    {
        using var home = new TempHome();
        var pidFile = Path.Combine(home.Path, "grandchild.pid");
        var neighbour = new ProcessChildLauncher().Start(["/bin/sh", "-c", "exec sleep 60"], Env()).Value;
        var child = new ProcessChildLauncher().Start(["/bin/sh", "-c", "trap '' TERM; sleep 60 & echo $! > \"$PID_FILE.new\"; mv \"$PID_FILE.new\" \"$PID_FILE\"; wait"], Env(("PID_FILE", pidFile))).Value;
        try
        {
            await Until(() => File.Exists(pidFile));
            var grandchild = int.Parse(await File.ReadAllTextAsync(pidFile, TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
            Expect.True(Running(grandchild));

            child.Dispose();

            await Until(() => !Running(grandchild));
            Expect.Equal(137, await child.Exited.WaitAsync(_deadline, TimeProvider.System, TestContext.Current.CancellationToken));
            Expect.True(!neighbour.Exited.IsCompleted);
        }
        finally
        {
            child.Dispose();
            neighbour.Dispose();
        }
    }

    // a killed process stays in /proc as a zombie until someone reaps it
    private static bool Running(int pid)
    {
        if (!OperatingSystem.IsLinux())
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        try
        {
            var stat = File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/stat"));
            return stat[(stat.LastIndexOf(')') + 2)..][0] != 'Z';
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static async Task Until(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            Expect.True(watch.Elapsed < _deadline);
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }
}
