using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Sandbox;

namespace Aw.Sindri.Tests.Sandbox.Seatbelt;

/// <summary>The process-group start (SB-9c): the argv, and the wrapper run both as a plain child (under <c lang="text">sindri session wrap</c>) and as a session leader.</summary>
[Lane(TestLane.Integration)]
public sealed class ProcessGroupScopeArgvTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-pgargv-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Start_is_the_perl_wrapper_the_group_file_and_the_inner_command()
    {
        var argv = ProcessGroupScopeArgv.Start("/l/pgroups", "LCH-abc", ["env", "-i", "x"]);

        Assert.Equal(["/usr/bin/perl", "-e", ExecScope.MacScript, "/l/pgroups/LCH-abc.pgid", "env", "-i", "x"], argv, StringComparer.Ordinal);
    }

    [Fact]
    public void Prepare_removes_a_group_file_left_by_an_earlier_start_even_when_this_start_then_fails()
    {
        var groups = _dir + "/pgroups";
        ProcessGroupFiles.WritePgid(groups, "LCH-a", 600);

        var argv = ProcessGroupScopeArgv.Prepare(groups, "LCH-a", ["true"]);   // the start itself is never run here, as if it failed at once

        Assert.False(File.Exists(groups + "/LCH-a.pgid"));
        Assert.Equal(ProcessGroupScopeArgv.Start(groups, "LCH-a", ["true"]), argv, StringComparer.Ordinal);
    }

    [Fact]
    public void A_unit_with_a_path_separator_is_refused() =>
        _ = Assert.Throws<ArgumentException>(() => ProcessGroupScopeArgv.Start("/l/pgroups", "../x", ["true"]));

    [Fact]
    public async Task A_session_leader_writes_its_group_id_and_runs_the_command()
    {
        Assert.SkipUnless(File.Exists("/usr/bin/setsid") || File.Exists("/bin/setsid"), "setsid is not installed");
        Assert.SkipUnless(File.Exists("/usr/bin/perl"), "perl is not installed");
        var argv = ProcessGroupScopeArgv.Start(_dir + "/pgroups", "LCH-a", ["/bin/sh", "-c", "exit 0"]);

        var (exit, _, _) = await Run(["setsid", "-w", .. argv]);

        Assert.Equal(0, exit);
        var written = (await File.ReadAllTextAsync(_dir + "/pgroups/LCH-a.pgid", TestContext.Current.CancellationToken)).Trim();
        Assert.True(int.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out var pgid) && pgid > 1);
        Assert.False(File.Exists(_dir + "/pgroups/LCH-a.pgid.tmp"));
    }

    [Fact]
    public async Task A_plain_child_creates_its_own_process_group_writes_its_group_id_and_runs_the_command()
    {
        Assert.SkipUnless(File.Exists("/usr/bin/perl"), "perl is not installed");
        var argv = ProcessGroupScopeArgv.Start(_dir + "/pgroups", "LCH-b", ["/bin/sh", "-c", "printf '%s %s' \"$$\" \"$(ps -o pgid= -p $$ | tr -d ' ')\""]);

        var (exit, output, error) = await Run(argv);   // plain child of the test host, just like under 'sindri session wrap'

        Assert.True(exit == 0, string.Create(CultureInfo.InvariantCulture, $"expected exit 0, got {exit}: {error}"));
        var parts = output.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, parts.Length);
        Assert.Equal(parts[0], parts[1]);
        var written = (await File.ReadAllTextAsync(_dir + "/pgroups/LCH-b.pgid", TestContext.Current.CancellationToken)).Trim();
        Assert.Equal(parts[1], written);
        Assert.False(File.Exists(_dir + "/pgroups/LCH-b.pgid.tmp"));
    }

    private static async Task<(int Exit, string Output, string Error)> Run(IReadOnlyList<string> argv)
    {
        using var process = new Process { StartInfo = new ProcessStartInfo(argv[0]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
        foreach (var a in argv.Skip(1))
        {
            process.StartInfo.ArgumentList.Add(a);
        }

        _ = process.Start();
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = await process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, output, error);
    }
}
