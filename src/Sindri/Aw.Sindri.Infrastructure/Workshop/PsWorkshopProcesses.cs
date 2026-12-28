using System.Globalization;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// <see cref="IWorkshopProcesses"/> from macOS's ps. It shows no environment for Apple's own programs (perl, sh), so those are found by their group, their parent or their recorded id.
/// </summary>
/// <param name="tools">Runs ps.</param>
/// <param name="uid">This user.</param>
internal sealed class PsWorkshopProcesses(IMacTools tools, int uid) : IWorkshopProcesses
{
    private const string Lsof = "/usr/sbin/lsof";
    private const int StartColumn = 5;
    private const int CommandColumn = 10;

    private static readonly string[] _arguments = ["-axwwE", "-o", "pid=,ppid=,pgid=,uid=,stat=,lstart=,command="];

    /// <summary>Gets a fixed name: ps gives the time of day a process started, which a restart of the computer never repeats.</summary>
    public string Boot => "macos";

    public IReadOnlyList<WorkshopProcess>? Read(string run) =>
        tools.Run(PsOutput.Tool, _arguments, CancellationToken.None) is { } output ? Parse(output, uid, run) : null;

    public long? Started(int pid) => Read(string.Empty)?.FirstOrDefault(p => p.Pid == pid)?.Started;

    public IReadOnlyList<WorkshopListener> Listeners(int port) =>
        tools.Run(Lsof, ["-nP", string.Create(CultureInfo.InvariantCulture, $"-iTCP:{port}"), "-sTCP:LISTEN", "-Fpc"], CancellationToken.None) is { } output ? Listening(output) : [];

    public void Signal(WorkshopProcess process, int signal)
    {
        if (Started(process.Pid) == process.Started)
        {
            _ = Libc.Signal(process.Pid, signal);
        }
    }

    /// <summary>Reads lsof's fields: a 'p' line with the process, then a 'c' line with its name.</summary>
    /// <param name="output">What lsof printed.</param>
    /// <returns>The programs.</returns>
    internal static IReadOnlyList<WorkshopListener> Listening(string output)
    {
        var found = new List<WorkshopListener>();
        foreach (var line in output.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith('p') && Number(line[1..]) is { } pid)
            {
                found.Add(new WorkshopListener([pid], Name: null));
            }
            else if (line.StartsWith('c') && found.Count > 0)
            {
                found[^1] = found[^1] with { Name = line[1..] };
            }
        }

        return found;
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
