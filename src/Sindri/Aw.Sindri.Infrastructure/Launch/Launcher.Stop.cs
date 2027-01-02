using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Stopping sessions: one on every host, or the ones a stop of Sindri ends.</summary>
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
    public async ValueTask<int> StopAll(IReadOnlyCollection<LaunchId> launches, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launches);

        // only sessions on Sindri's own tmux socket; a host that can't be asked leaves its row to the sweep. Together, so one slow final token read doesn't hold up the others' stops
        var stops = launches.Distinct().Where(OnTmux).Select(launch => Interrupt(launch, cancellationToken));
        var ended = await Task.WhenAll(stops).ConfigureAwait(false);
        return ended.Count(static e => e);
    }

    // why: a launch that a process before this one started is not remembered here; its session is on tmux when tmux has one, and a stop of a session no host has is a success
    private bool OnTmux(LaunchId launch) => !_started.TryGetValue(launch, out var started) || started.Host.Kind == HostKind.Tmux;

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
