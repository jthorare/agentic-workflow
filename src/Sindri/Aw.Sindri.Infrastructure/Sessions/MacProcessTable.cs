using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The process table on macOS (collector spec §4.1 steps 1, 2, 5, 6): ps for the table, the argument block for argv[0] and the environment,
/// lsof for the working directory and the open descriptors. Every tool runs from its absolute path.
/// The argument block of a process whose start time and command did not change is read again only after 30 seconds, as the /proc table does (#6418): one for each process of the box every 2 s kept an idle serve busy (#5742).
/// </summary>
/// <param name="tools">Runs ps and lsof.</param>
/// <param name="arguments">Reads a process's argument block.</param>
/// <param name="ownUid">The uid that counts as ours.</param>
/// <param name="clock">Ages what is remembered about a process.</param>
internal sealed class MacProcessTable(IMacTools tools, IMacProcessArguments arguments, int ownUid, TimeProvider clock) : IProcessTable, IProcessBatch
{
    internal const string Ps = PsOutput.Tool;
    internal const string Lsof = "/usr/sbin/lsof";
    // A busy process holds hundreds of descriptors, and the one that is looked for may be the last (500 in a full test run, 2026-12-26).
    private const int FdLimit = 4096;

    private static readonly TimeSpan _remembered = TimeSpan.FromSeconds(30);

    // Passes can overlap (an abandoned one still runs, and other callers read the table).
    private readonly ConcurrentDictionary<int, Known> _known = new();

    public Result<IReadOnlyList<ProcessEntry>> Read(CancellationToken cancellationToken)
    {
        var output = tools.Run(Ps, PsOutput.Arguments, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.ApiTimeout.With("the process table read was cancelled");
        }

        if (output is null)
        {
            return UnavailableReasons.ToError(UnavailableReason.UnsupportedPlatform);   // no ps here: neither /proc nor ps reads the table
        }

        var rows = PsOutput.Parse(output, ownUid);
        Forget([.. rows.Select(static r => r.Pid)]);
        return rows.Count == 0
            ? UnavailableReasons.ToError(UnavailableReason.ProcUnreadable)
            : Results.Success<IReadOnlyList<ProcessEntry>>([.. rows.OrderBy(static r => r.Pid).Select(Entry)]);
    }

    public IReadOnlyDictionary<string, string> Environment(int pid) =>
        EnvironmentAllowlist.Filter(arguments.Read(pid)?.Environment ?? new Dictionary<string, string>(StringComparer.Ordinal));

    public string? Cwd(int pid) =>
        tools.Run(Lsof, ["-a", "-p", Number(pid), "-d", "cwd", "-F", "n"], CancellationToken.None) is { } output ? MacLsof.Cwd(output) : null;

    public IReadOnlyList<string> OpenFiles(int pid) =>
        tools.Run(Lsof, ["-nP", "-a", "-p", Number(pid), "-d", "0-65535", "-F", "ftdn"], CancellationToken.None) is { } output ? MacLsof.OpenFiles(output, FdLimit) : [];

    public IProcessBatch Batch => this;

    public IReadOnlyDictionary<int, string>? Cwds(IReadOnlyCollection<int> pids, CancellationToken cancellationToken) =>
        Ask(pids, "cwd", cancellationToken)?.Select(static p => (p.Key, Cwd: MacLsof.Cwd(p.Value))).Where(static p => p.Cwd is not null).ToDictionary(static p => p.Key, static p => p.Cwd ?? string.Empty);

    public IReadOnlyDictionary<int, IReadOnlyList<string>>? OpenFiles(IReadOnlyCollection<int> pids, CancellationToken cancellationToken) =>
        Ask(pids, "0-65535", cancellationToken)?.ToDictionary(static p => p.Key, static p => MacLsof.OpenFiles(p.Value, FdLimit));

    // why: lsof exits 1 when one of the processes is gone, and still prints the others
    private IReadOnlyDictionary<int, string>? Ask(IReadOnlyCollection<int> pids, string descriptors, CancellationToken cancellationToken) =>
        tools.Run(Lsof, ["-nP", "-a", "-p", string.Join(',', pids.Select(Number)), "-d", descriptors, "-F", "pftdn"], cancellationToken) is { } output ? MacLsof.ByProcess(output) : null;

    private static string Number(int pid) => pid.ToString(CultureInfo.InvariantCulture);

    // why: ps's comm is the name the process was started as, a path for most and a title for some (a process may rewrite it), so only a path is an executable's
    private ProcessEntry Entry(PsRow row) => new(row.Pid, row.ParentPid, Name(row.Command), row.Tty, row.StartTicks)
    {
        Argv0 = ArgvZero(row),
        ExePath = row.Command[0] == '/' ? row.Command : null,
    };

    private string? ArgvZero(PsRow row)
    {
        var now = clock.GetUtcNow();
        if (_known.TryGetValue(row.Pid, out var known) && known.StartTicks == row.StartTicks && string.Equals(known.Command, row.Command, StringComparison.Ordinal) && now - known.ReadAt < _remembered)
        {
            return known.Argv0;
        }

        if (arguments.Read(row.Pid) is not { } block)
        {
            return null;   // not remembered: a process that is just starting has a block a moment later
        }

        _known[row.Pid] = new Known(row.StartTicks, row.Command, now, block.Argv0);
        return block.Argv0;
    }

    private void Forget(HashSet<int> present)
    {
        foreach (var (pid, _) in _known)
        {
            if (!present.Contains(pid))
            {
                _ = _known.TryRemove(pid, out _);
            }
        }
    }

    private static string Name(string command) => command[0] == '/' ? command[(command.LastIndexOf('/') + 1)..] : command;

    private sealed record Known(long StartTicks, string Command, DateTimeOffset ReadAt, string? Argv0);
}
