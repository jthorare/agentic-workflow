using System.Globalization;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Who listens on a port, from /proc. The processes are searched only when the port is taken.</summary>
internal static class ProcPortListeners
{
    private const int AddressField = 1;
    private const int StateField = 3;
    private const int InodeField = 9;
    private const string Listening = "0A";

    private static readonly string[] _tables = ["/proc/net/tcp", "/proc/net/tcp6"];

    /// <summary>The programs that listen on a port.</summary>
    /// <param name="port">The port.</param>
    /// <returns>One entry for each open address.</returns>
    internal static IReadOnlyList<WorkshopListener> Read(int port)
    {
        var ending = ":" + port.ToString("X4", CultureInfo.InvariantCulture);
        var sockets = _tables.SelectMany(Rows).Where(r => r.Length > InodeField && string.Equals(r[StateField], Listening, StringComparison.Ordinal) && r[AddressField].EndsWith(ending, StringComparison.Ordinal))
            .Select(static r => "socket:[" + r[InodeField] + "]").ToHashSet(StringComparer.Ordinal);
        if (sockets.Count == 0)
        {
            return [];
        }

        var holders = Directory.EnumerateDirectories("/proc").SelectMany(folder => Holds(folder, sockets)).ToLookup(static h => h.Socket, static h => h.Pid, StringComparer.Ordinal);
        return [.. sockets.Select(s => One([.. holders[s].Order()]))];
    }

    private static WorkshopListener One(IReadOnlyList<int> pids) =>
        new(pids, pids.Count == 0 ? null : ProcFiles.Stat(string.Create(CultureInfo.InvariantCulture, $"/proc/{pids[0]}/stat"))?.Comm);

    private static IEnumerable<(string Socket, int Pid)> Holds(string folder, HashSet<string> sockets)
    {
        if (!int.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
        {
            return [];
        }

        try
        {
            return [.. Directory.EnumerateFileSystemEntries(folder + "/fd").Select(ProcFiles.Link).OfType<string>().Where(sockets.Contains).Distinct(StringComparer.Ordinal).Select(s => (s, pid))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];   // it ended, or it belongs to another user
        }
    }

    private static IEnumerable<string[]> Rows(string table)
    {
        try
        {
            return [.. File.ReadLines(table).Select(static l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];   // a computer without IPv6 has no second table
        }
    }
}
