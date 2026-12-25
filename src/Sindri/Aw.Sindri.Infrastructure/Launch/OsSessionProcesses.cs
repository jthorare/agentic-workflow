using System.Globalization;
using System.Text;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary><see cref="ISessionProcesses"/> over /proc on Linux and ps on macOS.</summary>
internal sealed class OsSessionProcesses : ISessionProcesses
{
    private const int StateField = 0;
    private const int ParentField = 1;
    private const int StartField = 19;

    private readonly MacToolRunner _tools = new(MacToolRunner.CallBudget);
    private readonly int _ownUid = OwnUid.Read();

    public IReadOnlyList<SessionProcess>? Table(CancellationToken cancellationToken) =>
        OperatingSystem.IsLinux() ? ProcTable() : PsTable(PsOutput.Arguments, cancellationToken);

    public SessionProcess? One(int pid, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsLinux())
        {
            return ProcRow(pid);
        }

        var rows = PsTable(["-ww", "-p", Text(pid), "-o", PsOutput.Arguments[^1]], cancellationToken);
        return rows is { Count: 1 } ? rows[0] : null;
    }

    public string? CommandLine(int pid, CancellationToken cancellationToken)
    {
        var line = OperatingSystem.IsLinux() ? ProcCommandLine(pid) : _tools.Run(MacProcessTable.Ps, ["-ww", "-o", "command=", "-p", Text(pid)], cancellationToken);
        return string.IsNullOrWhiteSpace(line) ? null : line.Trim();
    }

    public void Signal(int pid, int signal) => _ = Libc.Signal(pid, signal);   // a process that just ended is what was wanted

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private List<SessionProcess>? PsTable(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        _tools.Run(MacProcessTable.Ps, arguments, cancellationToken) is { } output
            ? [.. PsOutput.Parse(output, _ownUid).Select(static row => new SessionProcess(row.Pid, row.ParentPid, row.StartTicks))]
            : null;

    private List<SessionProcess>? ProcTable()
    {
        try
        {
            List<SessionProcess> rows = [];
            foreach (var directory in Directory.EnumerateDirectories("/proc"))
            {
                if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && ProcRow(pid) is { } row)
                {
                    rows.Add(row);
                }
            }

            return rows;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private SessionProcess? ProcRow(int pid)
    {
        var directory = "/proc/" + Text(pid);
        if (ProcFiles.Stat(directory + "/stat") is not { Fields: { Length: > StartField } fields }
            || string.Equals(fields[StateField], "Z", StringComparison.Ordinal)
            || string.Equals(fields[StateField], "X", StringComparison.Ordinal)
            || ProcFiles.RealUid(directory + "/status") != _ownUid)
        {
            return null;
        }

        return int.TryParse(fields[ParentField], NumberStyles.None, CultureInfo.InvariantCulture, out var parent)
            && long.TryParse(fields[StartField], NumberStyles.None, CultureInfo.InvariantCulture, out var started)
                ? new SessionProcess(pid, parent, started)
                : null;
    }

    private static string? ProcCommandLine(int pid)
    {
        try
        {
            return Encoding.UTF8.GetString(File.ReadAllBytes("/proc/" + Text(pid) + "/cmdline")).Replace('\0', ' ');
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
