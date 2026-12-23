using System.Diagnostics;
using System.Globalization;

namespace Aw.Meta.Infrastructure.Processes;

/// <summary>The descendants of a process this runner started, read from /proc (Linux) or ps (macOS), and a polite stop for them.</summary>
internal static class ProcessTree
{
    /// <summary>The process and everything below it now.</summary>
    /// <param name="root">The process id.</param>
    /// <returns>The pids, the root first; empty when the process table can't be read.</returns>
    internal static IReadOnlyList<int> Of(int root) => [.. Snapshot(root).Select(p => p.Pid)];

    /// <summary>The process and everything below it now, each with its start time so a later signal can tell it from a reused pid.</summary>
    /// <param name="root">The process id.</param>
    /// <returns>The processes, the root first; empty when the process table can't be read.</returns>
    internal static IReadOnlyList<ProcessRef> Snapshot(int root)
    {
        var parents = new Dictionary<int, List<ProcessRef>>();
        foreach (var (pid, stat) in Table())
        {
            if (!parents.TryGetValue(stat.Parent, out var children))
            {
                parents[stat.Parent] = children = [];
            }

            children.Add(new ProcessRef(pid, stat.Start));
        }

        if (parents.Count == 0)
        {
            return [];
        }

        var tree = new List<ProcessRef> { new(root, Start(root) ?? string.Empty) };
        for (var i = 0; i < tree.Count; i++)
        {
            if (parents.TryGetValue(tree[i].Pid, out var below))
            {
                tree.AddRange(below);
            }
        }

        return tree;
    }

    /// <summary>Whether the process still runs: its pid exists, its start time is the recorded one, and it is not a zombie.</summary>
    /// <param name="process">The recorded process.</param>
    /// <returns>True when it is the same live process.</returns>
    internal static bool IsAlive(ProcessRef process) =>
        Read(process.Pid) is { } stat && stat.Start == process.Start && stat.State != 'Z';

    /// <summary>Whether a pid exists (any state).</summary>
    /// <param name="pid">The pid.</param>
    /// <returns>True when the process table has it.</returns>
    internal static bool Exists(int pid) => Read(pid) is not null;

    /// <summary>Sends SIGTERM to each pid.</summary>
    /// <param name="pids">The pids this runner started.</param>
    /// <returns>Whether the signal was sent.</returns>
    internal static Task<bool> Terminate(IReadOnlyList<int> pids) => Signal("TERM", pids);

    /// <summary>Sends SIGKILL to each pid.</summary>
    /// <param name="pids">The pids this runner started.</param>
    /// <returns>Whether the signal was sent.</returns>
    internal static Task<bool> Kill(IReadOnlyList<int> pids) => Signal("KILL", pids);

    private static async Task<bool> Signal(string signal, IReadOnlyList<int> pids)
    {
        if (pids.Count == 0)
        {
            return true;
        }

        var info = new ProcessStartInfo("kill") { UseShellExecute = false };
        info.ArgumentList.Add("-" + signal);
        info.ArgumentList.Add("--");
        foreach (var pid in pids)
        {
            info.ArgumentList.Add(pid.ToString(CultureInfo.InvariantCulture));
        }

        try
        {
            using var kill = Process.Start(info);
            if (kill is null)
            {
                return false;
            }

            await kill.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string? Start(int pid) => Read(pid)?.Start;

    private static StatLine? Read(int pid) => OperatingSystem.IsMacOS()
        ? Ps(["-p", pid.ToString(CultureInfo.InvariantCulture)]).Select(static row => (StatLine?)row.Stat).FirstOrDefault()
        : ReadProc(Path.Combine("/proc", pid.ToString(CultureInfo.InvariantCulture)));

    private static IEnumerable<(int Pid, StatLine Stat)> Table()
    {
        if (OperatingSystem.IsMacOS())
        {
            return Ps(["-ax"]);
        }

        var table = new List<(int, StatLine)>();
        try
        {
            foreach (var directory in Directory.EnumerateDirectories("/proc"))
            {
                if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && ReadProc(directory) is { } stat)
                {
                    table.Add((pid, stat));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return table;
    }

    // macOS has no /proc. lstart goes last because it holds spaces.
    private static List<(int Pid, StatLine Stat)> Ps(string[] which)
    {
        var info = new ProcessStartInfo("/bin/ps", [.. which, "-o", "pid=,ppid=,stat=,lstart="]) { UseShellExecute = false, RedirectStandardOutput = true };
        var rows = new List<(int, StatLine)>();
        try
        {
            using var ps = Process.Start(info);
            var output = ps?.StandardOutput.ReadToEnd() ?? string.Empty;
            ps?.WaitForExit();
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 4 && int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parent))
                {
                    rows.Add((pid, new StatLine(fields[2][0], parent, fields[3].Trim())));
                }
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return [];
        }

        return rows;
    }

    // State, parent pid and start time are the fields after the command name, which is in parentheses and may itself contain spaces and parentheses.
    private static StatLine? ReadProc(string directory)
    {
        try
        {
            var stat = File.ReadAllText(Path.Combine(directory, "stat"));
            var after = stat.LastIndexOf(')');
            var fields = after < 0 ? [] : stat[(after + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return fields.Length > 19 && int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parent) ? new StatLine(fields[0][0], parent, fields[19]) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private readonly record struct StatLine(char State, int Parent, string Start);
}
