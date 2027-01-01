using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Workflows.DevServer;

/// <summary>
/// The OS side of the dev server: finding 'temporal server start-dev' processes by their database (proc_listallpids + sysctl KERN_PROCARGS2 on macOS where setuid /bin/ps is blocked inside Seatbelt; ps elsewhere), reading their
/// ports from the command line, signalling them and running the CLI for its version. One home has one database, so the
/// database path is what identifies "our" server, whoever started it.
/// </summary>
internal static partial class DevServerProcesses
{
    private const string StartDev = " server start-dev ";
    private const string LibSystem = "/usr/lib/libSystem.dylib";
    private const int KernelControl = 1;     // CTL_KERN
    private const int ArgumentMax = 8;       // KERN_ARGMAX
    private const int ProcessArguments = 49; // KERN_PROCARGS2

    /// <summary>The dev servers running on <paramref name="database"/>, read from the OS process table.</summary>
    /// <param name="start">Makes the start info (the child-environment factory).</param>
    /// <param name="database">The absolute path of the SQLite file.</param>
    /// <returns>The servers, oldest pid first.</returns>
    public static IReadOnlyList<RunningTemporalServer> On(Func<string, IEnumerable<string>?, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> start, string database)
    {
        IEnumerable<string> lines = OperatingSystem.IsMacOS()
            ? ReadMacProcessLines()
            : Capture(start, "/bin/ps", "-axww", "-o", "pid=,command=").Split('\n');
        return [.. lines
            .Select(line => Parse(line.Trim(), database))
            .OfType<RunningTemporalServer>()
            .OrderBy(s => s.ProcessId)];
    }

    /// <summary>Reconstructs a <c lang="text">&lt;pid&gt; &lt;argv...&gt;</c> line from a macOS <c lang="text">KERN_PROCARGS2</c> buffer, or null when the block is malformed or empty.</summary>
    /// <param name="pid">The process id.</param>
    /// <param name="block">The raw <c lang="text">KERN_PROCARGS2</c> bytes.</param>
    /// <returns>The formatted line for <see cref="Parse"/>, or null.</returns>
    internal static string? ParseMacArgumentsLine(int pid, ReadOnlySpan<byte> block)
    {
        if (pid <= 0 || block.Length < sizeof(int) || BinaryPrimitives.ReadInt32LittleEndian(block) is not (var argc and > 0))
        {
            return null;
        }

        var rest = SkipExecutablePath(block[sizeof(int)..]);
        if (rest.IsEmpty)
        {
            return null;
        }

        var line = new StringBuilder().Append(pid.ToString(CultureInfo.InvariantCulture));
        return AppendArguments(line, rest, argc) > 0 ? line.ToString() : null;
    }

    private static ReadOnlySpan<byte> SkipExecutablePath(ReadOnlySpan<byte> block)
    {
        var pathEnd = block.IndexOf((byte)0);
        return pathEnd < 0 ? [] : block[pathEnd..].TrimStart((byte)0);
    }

    private static int AppendArguments(StringBuilder line, ReadOnlySpan<byte> rest, int argc)
    {
        var count = 0;
        for (var i = 0; i < argc && !rest.IsEmpty; i++)
        {
            var end = rest.IndexOf((byte)0);
            var argument = end < 0 ? rest : rest[..end];
            if (!argument.IsEmpty)
            {
                _ = line.Append(' ').Append(Encoding.UTF8.GetString(argument));
                count++;
            }

            rest = end < 0 ? [] : rest[(end + 1)..];
        }

        return count;
    }

    // why: macOS /bin/ps is setuid root, so sandbox-exec denies execvp('/bin/ps') with EPERM even under (allow default);
    // reading proc_listallpids + sysctl(KERN_PROCARGS2) in-process works identically inside and outside Seatbelt.
    private static List<string> ReadMacProcessLines()
    {
        List<string> lines = [];
        if (MacArgumentLimit() is not { } limit)
        {
            return lines;
        }

        var pids = MacProcessIds();
        if (pids.Length == 0)
        {
            return lines;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(limit);
        try
        {
            foreach (var pid in pids)
            {
                if (pid <= 0)
                {
                    continue;
                }

                int[] request = [KernelControl, ProcessArguments, pid];
                var length = (nuint)limit;
                if (Sysctl(ref request[0], 3, ref buffer[0], ref length, IntPtr.Zero, 0) == 0
                    && length > 0
                    && ParseMacArgumentsLine(pid, buffer.AsSpan(0, (int)length)) is { } line)
                {
                    lines.Add(line);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }

        return lines;
    }

    private static int[] MacProcessIds()
    {
        var count = ProcListAllPids(IntPtr.Zero, 0);
        if (count <= 0)
        {
            return [];
        }

        var pids = new int[(count * 2) + 16];
        var filled = ProcListAllPids(pids, pids.Length * sizeof(int));
        return filled > 0 ? pids[..Math.Min(filled, pids.Length)] : [];
    }

    private static int? MacArgumentLimit()
    {
        int[] request = [KernelControl, ArgumentMax];
        var size = new byte[sizeof(int)];
        var length = (nuint)sizeof(int);
        var limit = Sysctl(ref request[0], 2, ref size[0], ref length, IntPtr.Zero, 0) == 0 ? BinaryPrimitives.ReadInt32LittleEndian(size) : 0;
        return limit > sizeof(int) ? limit : null;
    }

    [LibraryImport(LibSystem, EntryPoint = "proc_listallpids")]
    private static partial int ProcListAllPids(IntPtr buffer, int bufferSize);

    [LibraryImport(LibSystem, EntryPoint = "proc_listallpids")]
    private static partial int ProcListAllPids([Out] int[] buffer, int bufferSize);

    [LibraryImport(LibSystem, EntryPoint = "sysctl")]
    private static partial int Sysctl(ref int name, uint nameLength, ref byte value, ref nuint valueLength, IntPtr newValue, nuint newLength);

    /// <summary>Reads one 'ps' line: a dev server on <paramref name="database"/> with a loopback frontend, or null.</summary>
    /// <param name="line">'&lt;pid&gt; &lt;command line&gt;'.</param>
    /// <param name="database">The database to match.</param>
    /// <returns>The server, or null when the line is something else.</returns>
    internal static RunningTemporalServer? Parse(string line, string database)
    {
        var start = line.IndexOf(StartDev, StringComparison.Ordinal);
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        if (start < 0 || space < 0 || !(line + " ").Contains($" --db-filename {database} ", StringComparison.Ordinal)
            || !int.TryParse(line.AsSpan(0, space), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
            || Flag(line, PortFlag) is not { } port)
        {
            return null;
        }

        return new RunningTemporalServer(pid, new IPEndPoint(IPAddress.Loopback, port), database)
        {
            UiPort = Flag(line, UiPortFlag) ?? 0,
            Executable = line[(space + 1)..start],
        };
    }

    /// <summary>The CLI's version ('temporal version 1.9.1 (Server …)' reads as 1.9.1), or null when it can't be read.</summary>
    /// <param name="start">Makes the start info (the child-environment factory).</param>
    /// <param name="executable">The 'temporal' executable.</param>
    /// <returns>The version.</returns>
    public static string? Version(Func<string, IEnumerable<string>?, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> start, string executable)
    {
        if (!File.Exists(executable))
        {
            return null;
        }

        var match = VersionLine.Match(Capture(start, executable, "--version"));
        return match.Success ? match.Groups["value"].Value : null;
    }

    /// <summary>Sends <paramref name="signal"/> ('TERM', 'KILL', 'STOP', 'CONT') to <paramref name="pid"/>.</summary>
    /// <param name="start">Makes the start info (the child-environment factory).</param>
    /// <param name="pid">The process.</param>
    /// <param name="signal">The signal's name.</param>
    public static void Signal(Func<string, IEnumerable<string>?, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> start, int pid, string signal) =>
        _ = Capture(start, "/bin/kill", "-s", signal, pid.ToString(CultureInfo.InvariantCulture));

    /// <summary>True when <paramref name="pid"/> no longer runs.</summary>
    /// <param name="pid">The process.</param>
    /// <returns>Whether it is gone.</returns>
    public static bool Gone(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;   // no process with that id
        }
        catch (InvalidOperationException)
        {
            return true;   // it exited while being read
        }
    }

    /// <summary>Runs <paramref name="file"/> to completion (at most 10 s) and returns its standard output.</summary>
    /// <param name="start">Makes the start info (the Infrastructure child-environment factory, passed in by the composition).</param>
    /// <param name="file">The executable.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>Its standard output.</returns>
    public static string Capture(Func<string, IEnumerable<string>?, IReadOnlyDictionary<string, string?>?, ProcessStartInfo> start, string file, params string[] arguments)
    {
        var info = start(file, arguments, null);
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{file} didn't start");
        var output = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(10_000))
        {
            process.Kill();
            throw new TimeoutException($"{file} didn't finish within 10 s");
        }

#pragma warning disable RS0030 // the child has exited, so its stream reaches end of file at once; this short-lived tool leaves no grandchild holding the pipe
        return output.GetAwaiter().GetResult();
#pragma warning restore RS0030
    }

    private static int? Flag(string line, Regex flag) =>
        flag.Match(line) is { Success: true } m && int.TryParse(m.Groups["value"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    [GeneratedRegex(@" --port (?<value>\d+)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PortFlag { get; }

    [GeneratedRegex(@" --ui-port (?<value>\d+)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UiPortFlag { get; }

    [GeneratedRegex(@"temporal version (?<value>\S+)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionLine { get; }
}
