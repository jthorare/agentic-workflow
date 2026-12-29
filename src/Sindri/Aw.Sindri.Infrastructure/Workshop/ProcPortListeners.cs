using System.Globalization;
using System.Net;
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
        var sockets = Sockets(port);
        if (sockets.Count == 0)
        {
            return [];
        }

        var holders = Directory.EnumerateDirectories("/proc").SelectMany(folder => Holds(folder, sockets)).ToLookup(static h => h.Socket, static h => h.Pid, StringComparer.Ordinal);
        return Resolve(sockets, holders, () => Sockets(port), Comm);
    }

    // why: a socket that closed between reading /proc/net/tcp and walking /proc/*/fd has no holder left; confirm it is still open before reporting it as another user's program (#7386)
    internal static IReadOnlyList<WorkshopListener> Resolve(
        IReadOnlyDictionary<string, IPAddress> sockets,
        ILookup<string, int> holders,
        Func<IReadOnlyDictionary<string, IPAddress>> recheck,
        Func<int, string?> comm)
    {
        IReadOnlyDictionary<string, IPAddress>? stillOpen = null;
        var found = new List<WorkshopListener>(sockets.Count);
        foreach (var (socket, address) in sockets)
        {
            int[] pids = [.. holders[socket].Order()];
            if (pids.Length == 0)
            {
                stillOpen ??= recheck();
                if (!stillOpen.ContainsKey(socket))
                {
                    continue;
                }
            }

            found.Add(new WorkshopListener(pids, pids.Length == 0 ? null : comm(pids[0]), address));
        }

        return found;
    }

    private static Dictionary<string, IPAddress> Sockets(int port)
    {
        var ending = ":" + port.ToString("X4", CultureInfo.InvariantCulture);
        return _tables.SelectMany(Rows).Where(r => r.Length > InodeField && string.Equals(r[StateField], Listening, StringComparison.Ordinal) && r[AddressField].EndsWith(ending, StringComparison.Ordinal))
            .DistinctBy(static r => r[InodeField], StringComparer.Ordinal).ToDictionary(static r => "socket:[" + r[InodeField] + "]", static r => Address(r[AddressField]), StringComparer.Ordinal);
    }

    private static string? Comm(int pid) => ProcFiles.Stat(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/stat"))?.Comm;

    /// <summary>Reads an address as the tables write it: words of 32 bits in the byte order of the computer.</summary>
    /// <param name="field">The address and the port.</param>
    /// <returns>The address.</returns>
    internal static IPAddress Address(string field) =>
        WorkshopAnswers.Plain(new IPAddress([.. field[..field.IndexOf(':', StringComparison.Ordinal)].Chunk(8).SelectMany(static word => BitConverter.GetBytes(uint.Parse(word, NumberStyles.HexNumber, CultureInfo.InvariantCulture)))]));

    private static IEnumerable<(string Socket, int Pid)> Holds(string folder, Dictionary<string, IPAddress> sockets)
    {
        if (!int.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
        {
            return [];
        }

        try
        {
            return [.. Directory.EnumerateFileSystemEntries(folder + "/fd").Select(ProcFiles.Link).OfType<string>().Where(sockets.ContainsKey).Distinct(StringComparer.Ordinal).Select(s => (s, pid))];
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
