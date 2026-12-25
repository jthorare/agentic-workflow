namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What ending a session needs from the operating system (issue 6289).</summary>
internal interface ISessionProcesses
{
    /// <summary>This user's running processes (no zombies), or null when they can't be read.</summary>
    public IReadOnlyList<SessionProcess>? Table(CancellationToken cancellationToken);

    /// <summary>One process as it is now; null when it ended or can't be read.</summary>
    public SessionProcess? One(int pid, CancellationToken cancellationToken);

    /// <summary>The process's arguments joined by spaces, or null when they can't be read. Never kept or logged: it can hold a prompt.</summary>
    public string? CommandLine(int pid, CancellationToken cancellationToken);

    /// <summary>Sends one signal to one process.</summary>
    public void Signal(int pid, int signal);
}
