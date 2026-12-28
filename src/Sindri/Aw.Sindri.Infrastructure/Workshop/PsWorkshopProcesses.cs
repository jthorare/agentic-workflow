using System.Globalization;
using System.Net;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// <see cref="IWorkshopProcesses"/> from macOS's ps. It shows no environment for Apple's own programs (perl, sh), so those are found by their group, their parent or their recorded id.
/// </summary>
/// <param name="tools">Runs ps.</param>
/// <param name="uid">This user.</param>
/// <param name="open">Where any program of this computer listens on a port, or null when that can't be read.</param>
internal sealed class PsWorkshopProcesses(IMacTools tools, int uid, Func<int, IReadOnlyList<IPAddress>?> open) : IWorkshopProcesses
{
    private const string Lsof = "/usr/sbin/lsof";
    private const string Columns = "pid=,ppid=,pgid=,uid=,stat=,lstart=,command=";
    private const int StartColumn = 5;
    private const int CommandColumn = 10;

    private static readonly string[] _arguments = ["-axwwE", "-o", Columns];

    /// <summary>Gets a fixed name: ps gives the time of day a process started, which a restart of the computer never repeats.</summary>
    public string Boot => "macos";

    public IReadOnlyList<WorkshopProcess>? Read(string run) =>
        tools.Run(PsOutput.Tool, _arguments, CancellationToken.None) is { } output ? Parse(output, uid, run) : null;

    public long? Started(int pid) =>
        tools.Run(PsOutput.Tool, ["-ww", "-o", Columns, "-p", pid.ToString(CultureInfo.InvariantCulture)], CancellationToken.None) is { } output ? Parse(output, uid, string.Empty).FirstOrDefault(p => p.Pid == pid)?.Started : null;

    public IReadOnlyList<WorkshopListener> Listeners(int port)
    {
        // why: lsof says nothing about the sockets of other users, and nothing at all when it fails; the system's own list has every address that is open, only without the program
        var all = open(port);
        var named = tools.Run(Lsof, ["-nP", string.Create(CultureInfo.InvariantCulture, $"-iTCP:{port}"), "-sTCP:LISTEN", "-Fpcn"], CancellationToken.None) is { } output ? Listening(output) : [];
        return all is null ? [.. named, new WorkshopListener([], Name: null)] : [.. named, .. all.Where(a => !named.Any(n => a.Equals(n.Address))).Select(static a => new WorkshopListener([], Name: null, a))];
    }

    public bool Signal(WorkshopProcess process, int signal)
    {
        if (Started(process.Pid) != process.Started)
        {
            return false;
        }

        _ = Libc.Signal(process.Pid, signal);
        return true;
    }

    /// <summary>Reads lsof's fields: a 'p' line with the process, a 'c' line with its name, then an 'n' line for each address.</summary>
    /// <param name="output">What lsof printed.</param>
    /// <returns>One entry for each address of a program.</returns>
    internal static IReadOnlyList<WorkshopListener> Listening(string output)
    {
        var found = new List<WorkshopListener>();
        var program = new WorkshopListener([], Name: null);
        foreach (var line in output.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith('p') && Number(line[1..]) is { } pid)
            {
                program = new WorkshopListener([pid], Name: null);
            }
            else if (line.StartsWith('c'))
            {
                program = program with { Name = line[1..] };
            }
            else if (line.StartsWith('n'))
            {
                found.Add(program with { Address = Address(line[1..]) });
            }
        }

        return found;
    }

    // '127.0.0.1:80', '[::1]:80', or '*:80' for every address
    private static IPAddress? Address(string text)
    {
        var host = text[..Math.Max(0, text.LastIndexOf(':'))].Trim('[', ']');
        return string.Equals(host, "*", StringComparison.Ordinal) ? IPAddress.Any : IPAddress.TryParse(host, out var address) ? WorkshopAnswers.Plain(address) : null;
    }

    /// <summary>Reads ps's rows.</summary>
    /// <param name="output">What ps printed.</param>
    /// <param name="uid">The user whose processes count.</param>
    /// <param name="run">The run whose mark is looked for; empty for none.</param>
    /// <returns>The processes.</returns>
    internal static IReadOnlyList<WorkshopProcess> Parse(string output, int uid, string run) =>
        [.. output.ReplaceLineEndings("\n").Split('\n').Select(line => Row(line, uid, run)).OfType<WorkshopProcess>()];

    private static WorkshopProcess? Row(string line, int uid, string run)
    {
        var columns = line.Split(' ', CommandColumn + 1, StringSplitOptions.RemoveEmptyEntries);
        if (columns.Length < CommandColumn || columns[4][0] is 'Z' || Number(columns[3]) != uid || PsStartTime.ToEpochSeconds(string.Join(' ', columns[StartColumn..CommandColumn])) is not { } started)
        {
            return null;
        }

        var marked = run.Length > 0 && columns.Length > CommandColumn && (columns[CommandColumn] + " ").Contains(" " + WorkshopEnvironment.Mark + "=" + run + " ", StringComparison.Ordinal);
        return Number(columns[0]) is { } pid && Number(columns[1]) is { } parent && Number(columns[2]) is { } group ? new WorkshopProcess(pid, parent, group, started, marked) : null;
    }

    private static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
}
