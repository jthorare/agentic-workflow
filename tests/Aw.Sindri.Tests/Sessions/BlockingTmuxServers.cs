using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>A tmux whose reads wait until released (a slow server on a busy box), and count how often they were started.</summary>
internal sealed class BlockingTmuxServers : ITmuxServers, IDisposable
{
    private readonly ManualResetEventSlim _gate = new(initialState: false);

    public ReadSignal Reads { get; } = new();

    public void Release() => _gate.Set();

    public Result<TmuxServerView> Read(string socket, CancellationToken cancellationToken)
    {
        Reads.Increment();
        _ = _gate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
        return SindriErrors.SessionSourceFailed.With("tmux");
    }

    public void Dispose() => _gate.Dispose();
}
