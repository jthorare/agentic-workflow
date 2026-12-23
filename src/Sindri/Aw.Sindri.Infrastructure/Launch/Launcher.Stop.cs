using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Stopping sessions: one on every host, or all of them when Sindri stops.</summary>
internal sealed partial class Launcher
{
    /// <summary>
    /// Stops the launch's session on the tmux host and on every other host (T3): a launch's row doesn't say which host it used, and a stop of a session a host
    /// doesn't have is a success. The stop succeeds only when every host could be asked.
    /// </summary>
    private async ValueTask<Result<Unit>> StopOnEveryHost(LaunchId launch, CancellationToken cancellationToken)
    {
        var stopped = await parts.HostFor(false).Stop(new HostRef(HostKind.Tmux, SessionName(launch)), cancellationToken).ConfigureAwait(false);
        foreach (var other in parts.OtherHosts)
        {
            var also = await other.Stop(new HostRef(other.Kind, SessionName(launch)), cancellationToken).ConfigureAwait(false);
            stopped = stopped.IsError ? stopped : also;
        }

        return stopped;
    }

    /// <inheritdoc/>
    public async ValueTask<int> StopAll(CancellationToken cancellationToken)
    {
        // only sessions on Sindri's own tmux socket; a host that can't be asked leaves its row to the sweep. Together, so one slow final token read doesn't hold up the others' stops
        var stops = _started.ToArray().Where(static s => s.Value.Host.Kind == HostKind.Tmux).Select(s => Interrupt(s.Key, cancellationToken));
        var ended = await Task.WhenAll(stops).ConfigureAwait(false);
        return ended.Count(static e => e);
    }

    private async Task<bool> Interrupt(LaunchId launch, CancellationToken cancellationToken)
    {
        parts.Interrupting(launch, true);
        var stopped = (await Stop(launch, cancellationToken).ConfigureAwait(false)).IsSuccess;
        if (!stopped)
        {
            parts.Interrupting(launch, false);
        }

        return stopped;
    }
}
