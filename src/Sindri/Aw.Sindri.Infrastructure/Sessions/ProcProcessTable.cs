using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The process table over /proc (collector spec §4.1 steps 1, 2, 5, 6; CI-3). The root is injectable (AW_SESSIONS_PROC_ROOT, a test override). A process is
/// the current user's when its status file's 'Uid:' line says so: compared with an own uid passed in, never the owner of the directory.
/// Every pass reads each stat file. The status, cmdline and exe of a process whose start time and command name did not change are
/// read again only after 30 seconds: reading all of them every 2 s was most of an idle serve's CPU time (#6418).
/// </summary>
/// <param name="root">The /proc directory (or a fixture tree shaped like it).</param>
/// <param name="ownUid">The uid that counts as ours.</param>
/// <param name="clock">Ages what is remembered about a process.</param>
internal sealed class ProcProcessTable(string root, int ownUid, TimeProvider clock) : IProcessTable
{
    // A busy process holds hundreds of descriptors, and the one that is looked for may be the last (500 in a full test run, 2026-12-26).
    private const int FdLimit = 4096;

    private static readonly TimeSpan _remembered = TimeSpan.FromSeconds(30);

    // Passes can overlap (an abandoned one still runs, and other callers read the table).
    private readonly ConcurrentDictionary<int, Known> _known = new();

    public Result<IReadOnlyList<ProcessEntry>> Read(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root))
        {
            return UnavailableReasons.ToError(UnavailableReason.UnsupportedPlatform);   // no /proc here (macOS, Windows)
        }

        IEnumerable<string> directories;
        try
        {
            directories = [.. Directory.EnumerateDirectories(root)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Unreadable();
        }

        var table = new List<ProcessEntry>();
        var present = new HashSet<int>();
        foreach (var directory in directories)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return SindriErrors.ApiTimeout.With("the process table read was cancelled");
            }

            if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && present.Add(pid) && Entry(pid, directory) is { } entry)
            {
                table.Add(entry);
            }
        }

        Forget(present);
        return table.Count == 0 ? Unreadable() : Results.Success<IReadOnlyList<ProcessEntry>>([.. table.OrderBy(static p => p.Pid)]);
    }

    public IReadOnlyDictionary<string, string> Environment(int pid) =>
        EnvironmentAllowlist.Filter(ProcFiles.Environ(Path.Combine(Dir(pid), "environ")));

    public string? Cwd(int pid) => ProcFiles.Link(Path.Combine(Dir(pid), "cwd"));

    public IReadOnlyList<string> OpenFiles(int pid)
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(Path.Combine(Dir(pid), "fd")).Take(FdLimit).Select(ProcFiles.Link).OfType<string>()];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static Error Unreadable() => UnavailableReasons.ToError(UnavailableReason.ProcUnreadable);

    private string Dir(int pid) => Path.Combine(root, pid.ToString(CultureInfo.InvariantCulture));

    private ProcessEntry? Entry(int pid, string directory)
    {
        if (ProcFiles.Stat(Path.Combine(directory, "stat")) is not var (comm, fields) || fields.Length < 20)
        {
            return null;
        }

        if (string.Equals(fields[0], "Z", StringComparison.Ordinal) || string.Equals(fields[0], "X", StringComparison.Ordinal) || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parent)
            || !int.TryParse(fields[4], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var tty)
            || !long.TryParse(fields[19], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks))
        {
            return null;
        }

        return Identity(pid, directory, ticks, comm) is { Ours: true } known
            ? new ProcessEntry(pid, parent, comm, tty, ticks) { Argv0 = known.Argv0, ExePath = known.ExePath }
            : null;
    }

    private Known? Identity(int pid, string directory, long ticks, string comm)
    {
        var now = clock.GetUtcNow();
        if (_known.TryGetValue(pid, out var known) && known.StartTicks == ticks && string.Equals(known.Comm, comm, StringComparison.Ordinal) && now - known.ReadAt < _remembered)
        {
            return known;
        }

        if (ProcFiles.RealUid(Path.Combine(directory, "status")) is not { } uid)
        {
            return null;
        }

        var ours = uid == ownUid;
        return _known[pid] = new Known(ticks, comm, now, ours)
        {
            Argv0 = ours ? ProcFiles.ArgvZero(Path.Combine(directory, "cmdline")) : null,
            ExePath = ours ? ProcFiles.Link(Path.Combine(directory, "exe")) : null,
        };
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

    private sealed record Known(long StartTicks, string Comm, DateTimeOffset ReadAt, bool Ours)
    {
        public string? Argv0 { get; init; }

        public string? ExePath { get; init; }
    }
}
