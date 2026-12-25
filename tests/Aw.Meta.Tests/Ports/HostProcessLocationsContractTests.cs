using System.Diagnostics;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Infrastructure.Processes;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Integration)]
public sealed class HostProcessLocationsContractTests : ProcessLocationsContract, IDisposable
{
    private readonly List<Process> _started = [];
    private readonly List<string> _directories = [];

    protected override IProcessLocations Create() =>
        OperatingSystem.IsMacOS()
            ? new MacProcessLocations(new MacHostReader(Path.GetTempPath(), new SystemCommandRunner(), MacToolPaths.Default, DiskSpace.Free), Environment.ProcessId)
            : new ProcProcessLocations();

    [Fact]
    public async Task The_scanning_process_is_listed_as_an_invoker()
    {
        var scan = await Create().Locations([], TestContext.Current.CancellationToken);

        Assert.Contains(scan.Value, p => p.Pid == Environment.ProcessId && p.IsInvoker);
    }

    [Fact]
    public async Task On_macOS_a_scan_keeps_only_paths_inside_the_asked_directories_and_still_finds_a_file_held_from_outside()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "lsof is the macOS scan; /proc keeps every path");
        var asked = NewDirectory();
        var elsewhere = NewDirectory();
        var inside = StartProcessIn(asked);
        var outside = StartProcessIn(elsewhere);
        var file = Path.Combine(asked, "held.log");
        await File.WriteAllTextAsync(file, "x\n", TestContext.Current.CancellationToken);
        var holder = Start("tail", elsewhere, "-f", file);
        // tail prints the line once it has the file open
        Assert.Equal("x", await holder.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken));

        var scan = await Create().Locations([asked], TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal([asked], Assert.Single(scan.Value, p => p.Pid == inside).Paths);
        Assert.Equal([file], Assert.Single(scan.Value, p => p.Pid == holder.Id).Paths);
        Assert.Empty(Assert.Single(scan.Value, p => p.Pid == outside).Paths);
    }

    // Without a UTF-8 locale lsof prints every byte of a non-ASCII letter as \xhh.
    [Fact]
    public async Task On_macOS_under_LC_ALL_C_a_process_in_a_directory_with_an_accent_a_space_and_a_backslash_is_found()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "lsof is the macOS scan");
        var directory = Path.Combine(NewDirectory(), "cafe\u0301 back\\slash \u00e9");
        _ = Directory.CreateDirectory(directory);
        var pid = StartProcessIn(directory);
        var reader = new MacHostReader(Path.GetTempPath(), new PlainLocale(), MacToolPaths.Default, DiskSpace.Free);

        var scan = await new MacProcessLocations(reader, Environment.ProcessId).Locations([directory], TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal(directory, Assert.Single(Assert.Single(scan.Value, p => p.Pid == pid).Paths));
    }

    // `script` gives the shell a new terminal and returns when the shell ends; the sleep ignores the hangup, so it lives on with its
    // output on a terminal that is gone, which lsof names "(revoked)" without a type.
    [Fact]
    public async Task On_macOS_a_process_whose_terminal_is_gone_does_not_stop_the_scan()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "lsof is the macOS scan");
        var directory = NewDirectory();
        // script reads its own stdin, which must not be the test host's
        var script = Start("/bin/sh", directory, "-c", "exec /usr/bin/script -q /dev/null /bin/sh -c \"trap '' HUP; /bin/sleep 120 & echo pid=\\$!\" </dev/null");
        var output = await script.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await script.WaitForExitAsync(TestContext.Current.CancellationToken);
        var printed = output[(output.IndexOf("pid=", StringComparison.Ordinal) + "pid=".Length)..];
        var pid = int.Parse([.. printed.TakeWhile(char.IsAsciiDigit)], CultureInfo.InvariantCulture);
        using var survivor = Process.GetProcessById(pid);
        try
        {
            var listing = await new SystemCommandRunner().Run(new CommandRequest(["/usr/sbin/lsof", "-w", "-n", "-a", "-p", pid.ToString(CultureInfo.InvariantCulture), "-F", "n"], TimeSpan.FromSeconds(15)), TestContext.Current.CancellationToken);
            var scan = await Create().Locations([directory], TestContext.Current.CancellationToken);

            Assert.Contains("n(revoked)", listing.Value.Stdout, StringComparison.Ordinal);
            Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
            Assert.Equal([directory], Assert.Single(scan.Value, p => p.Pid == pid).Paths);
        }
        finally
        {
            survivor.Kill();
        }
    }

    private sealed class PlainLocale : ICommandRunner
    {
        public ValueTask<Result<CommandResult>> Run(CommandRequest request, CancellationToken cancellationToken) =>
            new SystemCommandRunner().Run(request with { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["LC_ALL"] = "C" } }, cancellationToken);
    }

    private Process Start(string program, string directory, params string[] arguments)
    {
        var info = new ProcessStartInfo(program) { UseShellExecute = false, WorkingDirectory = directory, RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        var process = Process.Start(info) ?? throw new InvalidOperationException(program + " did not start");
        _started.Add(process);
        return process;
    }

    protected override int StartProcessIn(string directory)
    {
        var info = new ProcessStartInfo("sleep") { UseShellExecute = false, WorkingDirectory = directory };
        info.ArgumentList.Add("120");
        var process = Process.Start(info) ?? throw new InvalidOperationException("sleep did not start");
        _started.Add(process);
        return process.Id;
    }

    protected override string NewDirectory()
    {
        var path = RealPath.Of(Directory.CreateTempSubdirectory("aw-meta-scan-").FullName);
        _directories.Add(path);
        return Path.GetFullPath(path);
    }

    public void Dispose()
    {
        foreach (var process in _started)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            process.WaitForExit();
            process.Dispose();
        }

        foreach (var directory in _directories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
