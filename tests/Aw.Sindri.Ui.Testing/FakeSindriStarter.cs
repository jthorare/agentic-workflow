using Aw.Kernel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Testing;

/// <summary>A head that can start Sindri, as the desktop can: the views then offer Start and Restart. It starts no process.</summary>
internal sealed class FakeSindriStarter : ISindriStarter
{
    public event EventHandler<SindriExitedEventArgs>? Exited { add { } remove { } }

    public int Launch => 0;

    public string LogPath => "/logs/serve.log";

    public int Starts { get; private set; }

    public Result<SindriStartOutcome> Start()
    {
        Starts++;
        return SindriStartOutcome.Started;
    }

    public void Release()
    {
    }

    public string? LastError() => null;

    public DateTimeOffset? StartedAt(int pid) => null;

    public bool IsRunning(int pid, DateTimeOffset? startedAt) => false;
}
