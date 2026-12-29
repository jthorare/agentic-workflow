using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>The real processes, which don't hear a signal while <see cref="Deaf"/> is set, and whose list can't be read as often as <see cref="Blind"/> says.</summary>
/// <param name="real">The processes of this computer.</param>
internal sealed class DeafProcesses(IWorkshopProcesses real) : IWorkshopProcesses
{
    private int _reads;

    public string Boot => real.Boot;

    internal bool Deaf { get; set; }

    /// <summary>Gets how many of the first reads fail.</summary>
    internal int Blind { get; init; }

    /// <summary>Gets how long such a read takes.</summary>
    internal TimeSpan Slow { get; init; }

    public IReadOnlyList<WorkshopProcess>? Read(string run)
    {
        if (++_reads > Blind)
        {
            return real.Read(run);
        }

        _ = TestContext.Current.CancellationToken.WaitHandle.WaitOne(Slow);
        return null;
    }

    public long? Started(int pid) => real.Started(pid);

    public IReadOnlyList<WorkshopListener> Listeners(int port) => real.Listeners(port);

    public bool Signal(WorkshopProcess process, int signal) => !Deaf && real.Signal(process, signal);
}
