using Aw.Kernel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>A starter that only counts the starts asked of it.</summary>
internal sealed class SetupCountingStarter : ISindriStarter
{
    public event EventHandler<SindriExitedEventArgs>? Exited { add { } remove { } }

    public int Starts { get; private set; }

    public int Launch => Starts;

    public string LogPath => "/logs/serve.log";

    public void Release()
    {
    }

    public string? LastError() => null;

    public Result<SindriStartOutcome> Start()
    {
        Starts++;
        return SindriStartOutcome.Started;
    }
}
