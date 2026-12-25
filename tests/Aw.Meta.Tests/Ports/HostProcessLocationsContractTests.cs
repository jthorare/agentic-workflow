using System.Diagnostics;
using Aw.Kernel.Testing;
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
