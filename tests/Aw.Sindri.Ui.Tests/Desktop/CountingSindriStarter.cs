using Aw.Kernel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>A starter that only counts the starts asked of it, and answers each with <see cref="Outcome"/>.</summary>
internal sealed class CountingSindriStarter : ISindriStarter
{
    public event EventHandler<SindriExitedEventArgs>? Exited;

    public string? Error { get; init; }

    public SindriStartOutcome Outcome { get; init; } = SindriStartOutcome.Started;

    public int Starts { get; private set; }

    public int Launch => Starts;

    public string LogPath => "/logs/serve.log";

    public void Release()
    {
    }

    public DateTimeOffset? StartedAt(int pid) => null;

    public bool IsRunning(int pid, DateTimeOffset? startedAt) => false;

    public string? LastError() => Error;

    public void Exit(int code) => Exited?.Invoke(this, new SindriExitedEventArgs(Launch, code));

    public Result<SindriStartOutcome> Start()
    {
        Starts++;
        return Outcome;
    }
}
