using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Host.Daemon;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Idle sleep through the system's own tools: 'caffeinate -i' on macOS and 'systemd-inhibit --what=idle' on Linux. Each runs as a child that ends when serve's process
/// ends, so a crashed serve never keeps a computer awake. Neither stops a person from putting the computer to sleep, and neither keeps it awake with the lid closed.
/// </summary>
/// <param name="tool">Runs 'pmset'.</param>
/// <param name="startChild">Makes the start info with the child environment applied (Composition.StartChild).</param>
/// <param name="isMacOs">Whether this is macOS.</param>
internal sealed class SystemSleepGuard(DaemonTool tool, Func<string, IEnumerable<string>?, ProcessStartInfo> startChild, bool isMacOs) : ISleepGuard
{
    public async ValueTask<bool> OnPower(CancellationToken cancellationToken) => isMacOs
        ? PowerSource.FromPmset((await tool("/usr/bin/pmset", ["-g", "batt"], cancellationToken).ConfigureAwait(false)).Output)
        : PowerSource.FromLinux(PowerSource.LinuxSupplies);

    public bool CanHold => File.Exists(Command(isMacOs, Environment.ProcessId)[0]);

    public ISleepHold? Hold()
    {
        var command = Command(isMacOs, Environment.ProcessId);
        if (!File.Exists(command[0]))
        {
            return null;
        }

        var start = startChild(command[0], command.Skip(1));
        (start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError) = (true, true, true);
        try
        {
            return Process.Start(start) is { } process ? new ChildHold(process) : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;   // the tool is there and can't run
        }
    }

    /// <summary>The command that holds idle sleep off while process <paramref name="pid"/> lives.</summary>
    /// <param name="isMacOs">Whether this is macOS.</param>
    /// <param name="pid">Serve's process id.</param>
    /// <returns>The program and its arguments.</returns>
    internal static IReadOnlyList<string> Command(bool isMacOs, int pid)
    {
        var serve = pid.ToString(CultureInfo.InvariantCulture);
        return isMacOs
            ? ["/usr/bin/caffeinate", "-i", "-w", serve]
            : ["/usr/bin/systemd-inhibit", "--what=idle", "--who=Sindri", "--why=Remote access is on", "--mode=block", "/usr/bin/tail", "--pid=" + serve, "-f", "/dev/null"];
    }

    private sealed class ChildHold(Process process) : ISleepHold
    {
        public bool Held => !process.HasExited;

        public void Dispose()
        {
            try
            {
                process.Kill(entireProcessTree: true);   // systemd-inhibit runs 'tail' as its own child
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
            {
                // it ended by itself, or a part of its tree can't be ended
            }
            finally
            {
                process.Dispose();
            }
        }
    }
}
