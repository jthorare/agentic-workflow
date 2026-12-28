using System.Diagnostics;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The tunnels' recorded processes: a pid counts only together with its start time, so a pid the OS gave to another program is never signalled.</summary>
internal sealed class RecordedProcesses(IProcessProbe probe) : ITunnelProcesses
{
    private const int Terminate = 15;

    /// <inheritdoc />
    public ProcessMark Self()
    {
        var self = probe.Self();
        return new ProcessMark(self.Pid, self.PidStart);
    }

    /// <inheritdoc />
    public bool Alive(ProcessMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        return probe.Facts(mark.Pid) is { Running: true, StartedAt: { } started } && started == mark.StartedAt;
    }

    /// <inheritdoc />
    public bool Stop(ProcessMark mark)
    {
        if (!Alive(mark))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            return Libc.Signal(mark.Pid, Terminate) == 0;
        }

        try
        {
            using var process = Process.GetProcessById(mark.Pid);
            process.Kill();
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
