using Aw.Kernel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>A starter that only counts the starts asked of it, and answers each with <see cref="Outcome"/>.</summary>
internal sealed class CountingSindriStarter : ISindriStarter
{
    public event EventHandler<SindriExitedEventArgs>? Exited { add { } remove { } }

    public SindriStartOutcome Outcome { get; init; } = SindriStartOutcome.Started;

    public int Starts { get; private set; }

    public int Launch => Starts;

    public string LogPath => "/logs/serve.log";

    public void Release()
    {
    }

    public string? LastError() => null;

    public DateTimeOffset? StartedAt(int pid) => null;

    public bool IsRunning(int pid, DateTimeOffset? startedAt) => false;

    public Result<SindriStartOutcome> Start()
    {
        Starts++;
        return Outcome;
    }
}
