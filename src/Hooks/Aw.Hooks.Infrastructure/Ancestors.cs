using System.Globalization;
using System.Runtime.InteropServices;

namespace Aw.Hooks.Infrastructure;

internal static partial class Ancestors
{
    internal sealed record Row(int Pid, int Parent, string Name, string Args, long Start, uint Uid, string Tty);

    internal static IEnumerable<Row> Walk(bool withArgs = false)
    {
        if (OperatingSystem.IsWindows())
        {
            yield break;
        }

        var pid = Parent();
        for (var i = 0; i < 50 && pid > 1 && (withArgs && OperatingSystem.IsMacOS() ? Darwin(pid, withArgs) : Inspect(pid)) is { } row; i++)
        {
            yield return row;
            pid = row.Parent;
        }
    }

    internal static bool OwnAgent(HooksSettings settings)
    {
        if (!int.TryParse(settings.Get("AW_META_LANE_PID"), CultureInfo.InvariantCulture, out var lane)
            || lane <= 1 || settings.Get("AW_META_LANE_AGENT") == "claude-code")
        {
            return false;
        }

        var runs = 0;
        string? previous = null;
        foreach (var row in Walk(withArgs: true))
        {
            if (row.Pid == lane)
            {
                return runs <= 1;
            }

            var named = NamedLikeAgent(row, settings.Get("AW_META_LANE_PROC"));
            if (named && !string.Equals(previous, row.Args, StringComparison.Ordinal))
            {
                runs++;
            }

            previous = named ? row.Args : null;
        }
        return false;
    }

    private static bool NamedLikeAgent(Row row, string? agent) => !string.IsNullOrEmpty(agent)
        && (string.Equals(row.Name, agent, StringComparison.Ordinal)
            || string.Equals(Path.GetFileName(row.Args.Split('\0')[0]), agent, StringComparison.Ordinal));

    internal static (int?, long?) Agent(string provider)
    {
        foreach (var row in Walk(withArgs: true).Take(8))
        {
            var name = provider switch { "claude-code" => "claude", "cursor" => "cursor-agent", _ => provider };
            if (row.Name == provider || row.Name == name || Path.GetFileName(row.Args.Split('\0')[0]) == name)
            {
                return (row.Pid, row.Start);
            }
        }
        return (null, null);
    }

    internal static Row? Inspect(int pid)
    {
        if (OperatingSystem.IsMacOS())
        {
            return Darwin(pid);
        }

        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        var stat = SafeRegularFile.ReadText(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/stat"));
        if (stat is null)
        {
            return null;
        }

        var cols = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
        var args = SafeRegularFile.ReadText(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/cmdline")) ?? "";
        var uid = SafeRegularFile.ReadText(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/status"))
            ?.Split('\n').FirstOrDefault(s => s.StartsWith("Uid:", StringComparison.Ordinal))
            ?.Split('\t')[1];
        var tty = int.Parse(cols[4], CultureInfo.InvariantCulture);
        return new(pid, int.Parse(cols[1], CultureInfo.InvariantCulture), Path.GetFileName(args.Split('\0')[0]), args,
            long.Parse(cols[19], CultureInfo.InvariantCulture), uint.Parse(uid ?? "4294967295", CultureInfo.InvariantCulture),
            tty > 0 ? (tty & 255).ToString(CultureInfo.InvariantCulture) : "");
    }

    private static unsafe Row? Darwin(int pid, bool withArgs = false)
    {
        // PROC_PIDTBSDINFO: pbi_ppid, pbi_uid, pbi_comm, pbi_tdev, pbi_start_tvsec.
        var row = stackalloc byte[136];
        if (PidInfo(pid, 3, 0, row, 136) != 136)
        {
            return null;
        }

        var dev = *(uint*)(row + 108);
        var tty = dev == uint.MaxValue ? "" : Marshal.PtrToStringUTF8(DeviceName(dev, 0x2000)) ?? "";
        var name = Marshal.PtrToStringUTF8((nint)(row + 48)) ?? "";
        return new(pid, *(int*)(row + 16), name, withArgs ? DarwinArgs(pid, name) : name, *(long*)(row + 120), *(uint*)(row + 20), tty);
    }

    private static unsafe string DarwinArgs(int pid, string fallback)
    {
        // KERN_PROCARGS2 returns argc, the executable and argv, followed by the environment.
        // Only keep argv for comparing consecutive agent processes.
        var keys = stackalloc int[3] { 1, 49, pid };
        var args = new byte[262144];
        var size = (nuint)args.Length;
        fixed (byte* data = args)
        {
            if (Sysctl(keys, 3, data, ref size, 0, 0) != 0 || size < 5)
            {
                return fallback;
            }
        }

        var count = BitConverter.ToInt32(args);
        var parts = System.Text.Encoding.UTF8.GetString(args, 4, (int)size - 4).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        return string.Join('\0', parts.Skip(1).Take(count));
    }

    [LibraryImport("libc", EntryPoint = "sysctl")]
    private static unsafe partial int Sysctl(int* name, uint length, byte* data, ref nuint size, nint next, nuint nextSize);

    internal static unsafe int[] Children(int pid)
    {
        if (OperatingSystem.IsMacOS())
        {
            var ids = new int[1024];
            fixed (int* data = ids)
            {
                return ids[..Math.Clamp(ListChildren(pid, data, ids.Length * 4), 0, ids.Length)];
            }
        }
        var text = SafeRegularFile.ReadText(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/task/{pid}/children")) ?? "";
        return [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => int.Parse(s, CultureInfo.InvariantCulture))];
    }

    [LibraryImport("libc", EntryPoint = "getppid")]
    private static partial int Parent();
    [LibraryImport("libc", EntryPoint = "devname")]
    private static partial nint DeviceName(uint dev, ushort mode);
    [LibraryImport("libproc.dylib", EntryPoint = "proc_pidinfo")]
    private static unsafe partial int PidInfo(int pid, int flavor, ulong arg, byte* buffer, int length);
    [LibraryImport("libproc.dylib", EntryPoint = "proc_listchildpids")]
    private static unsafe partial int ListChildren(int pid, int* data, int length);
}
