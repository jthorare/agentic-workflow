using System.Globalization;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Security;

public sealed class NativeGuardTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("lane-stop-check-exit-2-AW-META-014", "lane-stop-check-exit-2-AW-META-014")]
    [InlineData("lane-stop-check-exit-2-AW-META-014: private text", "unknown")]
    [InlineData("lane-stop-check-exit-2-AW-META-XYZ", "unknown")]
    public void Meta_failures_keep_only_the_numeric_code(string cause, string expected)
        => Assert.Equal(expected, FailOpenCauses.Sanitize(cause));

    [Fact, Trait("Lane", "unit")]
    public void Watchdog_cannot_signal_its_own_group_or_a_special_pid()
    {
        Assert.False(ProcessTreeWatchdog.SafeGroup(0, 42));
        Assert.False(ProcessTreeWatchdog.SafeGroup(-1, 42));
        Assert.False(ProcessTreeWatchdog.SafeGroup(1, 42));
        Assert.False(ProcessTreeWatchdog.SafeGroup(42, 42));
        Assert.True(ProcessTreeWatchdog.SafeGroup(43, 42));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("../tty", 23, 7, false)]
    [InlineData("..", 23, 7, false)]
    [InlineData("ttys004", 1, 7, false)]
    [InlineData("ttys004", 23, 8, false)]
    [InlineData("ttys004", 23, 7, true)]
    public void Winch_requires_one_tty_name_and_a_same_user_pid(string tty, int pid, uint owner, bool expected)
        => Assert.Equal(expected, WinchNotifier.Valid(tty, pid, 7, owner));

    [Theory, Trait("Lane", "integration")]
    [InlineData(42, true)]
    [InlineData(1, true)]
    [InlineData(43, true)]
    [InlineData(42, false)]
    [InlineData(1, false)]
    [InlineData(43, false)]
    public async Task Teardown_signals_only_an_isolated_group(int target, bool timeout)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return;
        }

        var signals = new List<(int Pid, int Signal)>();
        var runner = new ProcessRunner
        {
            Signals = new(_ => (target, 42), (pid, signal) => signals.Add((pid, signal))),
        };
        var request = new ProcessRunRequest
        {
            FileName = "/bin/sleep",
            Arguments = ["0.2"],
            Timeout = timeout ? TimeSpan.FromMilliseconds(20) : null,
        };
        var result = await runner.RunAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode); // The recording sender lets sleep finish.
        if (target == 43)
        {
            Assert.Equal([(-43, OperatingSystem.IsMacOS() ? 17 : 19), (-43, 9)], signals);
        }
        else
        {
            Assert.Empty(signals);
        }
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(1, 7, false)]
    [InlineData(23, 8, false)]
    [InlineData(23, 7, true)]
    public void Notify_sends_winch_only_to_a_same_user_process(int pid, uint owner, bool expected)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dir = root.CreateSubdirectory(".claude/shell_pid.d");
            File.WriteAllText(Path.Combine(dir.FullName, "ttys004"), pid.ToString(CultureInfo.InvariantCulture));
            var signals = new List<(int Pid, int Signal)>();
            WinchNotifier.Notify(new HooksSettings(_ => root.FullName), static () => "ttys004", 7,
                id => new Ancestors.Row(id, 2, "sh", "", 0, owner, "ttys004"), (id, signal) => signals.Add((id, signal)));
            if (expected)
            {
                Assert.Equal((pid, 28), Assert.Single(signals));
            }
            else
            {
                Assert.Empty(signals);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void Image_budget_counts_physical_files_and_refuses_an_escaping_parent_link()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dir = root.CreateSubdirectory("repo");
            _ = dir.CreateSubdirectory(".git");
            var files = new HookState(new HooksSettings(_ => root.FullName), new FakeTimeProvider());
            var outside = root.CreateSubdirectory("outside");
            File.WriteAllText(Path.Combine(outside.FullName, "escape.png"), "private");
            _ = Directory.CreateSymbolicLink(Path.Combine(dir.FullName, "link"), outside.FullName);
            var escape = Path.Combine(dir.FullName, "link", "escape.png");
            Assert.Empty(files.Images("done-gate", dir.FullName, escape));
            var paths = Enumerable.Range(0, 5).Select(i => Path.Combine(dir.FullName, string.Create(CultureInfo.InvariantCulture, $"{i}.png"))).ToArray();
            foreach (var path in paths)
            {
                File.WriteAllText(path, "x");
            }

            Assert.Equal(4, files.Images("done-gate", dir.FullName, string.Join(' ', paths)).Count);
            File.WriteAllBytes(paths[0], new byte[4194305]);
            Assert.Empty(files.Images("done-gate", dir.FullName, paths[0]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Timeout_closes_an_inherited_pipe_in_the_grandchild()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var runner = new ProcessRunner();
        var result = await runner.RunAsync(new ProcessRunRequest
        {
            FileName = "/bin/sh",
            Arguments = ["-c", "sleep 30 & wait"],
            Timeout = TimeSpan.FromMilliseconds(200),
        }, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
        Assert.True(result.TimedOut);
        Assert.Equal(124, result.ExitCode);
    }
}
