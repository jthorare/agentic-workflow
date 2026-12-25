using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Sends SIGTERM to a single verified pid; never a pattern kill or process-group kill.</summary>
internal sealed class PosixSessionSignaller : ISessionSignaller
{
    public bool Terminate(int pid) => pid > 1 && !OperatingSystem.IsWindows() && Libc.Signal(pid, 15) == 0;
}
