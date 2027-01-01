using System.Globalization;
using System.Runtime.InteropServices;

namespace Aw.Hooks.Infrastructure;

internal static partial class WinchNotifier
{
    internal static bool Valid(string tty, int pid, uint uid, uint owner) => pid > 1 && uid == owner && tty is not ("" or "." or "..")
        && tty.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    internal static void Notify(HooksSettings settings)
    {
        if (!OperatingSystem.IsWindows())
        {
            Notify(settings,
                static () => Ancestors.Walk().Take(8).Select(p => p.Tty).FirstOrDefault(t => t.Length > 0), Uid(),
                Ancestors.Inspect, (pid, signal) => _ = Kill(pid, signal));
        }
    }

    internal static void Notify(HooksSettings settings, Func<string?> findTty, uint uid, Func<int, Ancestors.Row?> inspect, Action<int, int> send)
    {
        var dir = settings.Get("HOME") + "/.claude/shell_pid.d";
        if (!Directory.Exists(dir) || SafeRegularFile.IsSymlink(dir))
        {
            return;
        }

        var tty = findTty();
        if (tty is null || !Valid(tty, 2, 0, 0))
        {
            return;
        }

        var value = SafeRegularFile.ReadFirstLineIfRegular(Path.Combine(dir, tty));
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && pid > 1
            && inspect(pid) is { } row && Valid(tty, pid, row.Uid, uid))
        {
            send(pid, 28);
        }
    }

    [LibraryImport("libc", EntryPoint = "getuid")]
    private static partial uint Uid();
    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int Kill(int pid, int signal);
}
