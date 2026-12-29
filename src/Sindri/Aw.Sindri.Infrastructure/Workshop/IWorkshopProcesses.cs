namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The processes of this computer, as ending a run needs them.</summary>
internal interface IWorkshopProcesses
{
    /// <summary>Gets the name of this start of the computer.</summary>
    public string Boot { get; }

    /// <summary>This user's live processes.</summary>
    /// <param name="run">The run whose mark is looked for.</param>
    /// <returns>The processes, or null when they can't be read now.</returns>
    public IReadOnlyList<WorkshopProcess>? Read(string run);

    /// <summary>When a process started, or null when it is gone.</summary>
    /// <param name="pid">Its id.</param>
    /// <returns>The start.</returns>
    public long? Started(int pid);

    /// <summary>The programs that listen on a port now.</summary>
    /// <param name="port">The port.</param>
    /// <returns>The programs, also those Sindri can't name.</returns>
    public IReadOnlyList<WorkshopListener> Listeners(int port);

    /// <summary>Sends a signal, when the process is still the one that was read.</summary>
    /// <param name="process">The process.</param>
    /// <param name="signal">The signal's number.</param>
    /// <returns>False when it is gone or can't be looked at now, so nothing was sent.</returns>
    public bool Signal(WorkshopProcess process, int signal);
}
