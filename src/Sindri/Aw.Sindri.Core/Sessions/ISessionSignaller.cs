namespace Aw.Sindri.Core.Sessions;

/// <summary>Sends SIGTERM to one verified session process id (#3023); never a pattern kill.</summary>
public interface ISessionSignaller
{
    /// <summary>Signals <paramref name="pid"/> with SIGTERM; returns false when the process is already gone.</summary>
    public bool Terminate(int pid);
}
