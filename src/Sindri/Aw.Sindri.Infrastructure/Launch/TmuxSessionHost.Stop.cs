using System.ComponentModel;
using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

// Ending a session and what it started: kill-session, where a session that is already gone counts as stopped and an unknown failure does not.
internal sealed partial class TmuxSessionHost
{
    private static readonly TimeSpan _stopRetryPause = TimeSpan.FromMilliseconds(100);

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Stop(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var processes = await Processes(host.Name, Target(host), cancellationToken).ConfigureAwait(false);
            var killed = await KillSession(host, cancellationToken).ConfigureAwait(false);
            if (killed.IsSuccess && processes is not null && !await processes.End().ConfigureAwait(false))
            {
                Warn($"processes of {host.Name} may still run after it was ended");
            }

            return killed;
        }
        catch (Win32Exception)
        {
            return Unit.Value;   // no tmux, so no session to end
        }
    }

    private async ValueTask<Result<Unit>> KillSession(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var killed = await Run(["kill-session", "-t", Target(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            if (killed.ExitCode != 0 && !IsGone(killed.Error))
            {
                // why (#3434): a server that is exiting (its last session just ended) answers "server exited unexpectedly" or "no current target";
                // asked once more it says "no server running". Only that second answer decides, so an unknown text is never taken as "gone".
                await Task.Delay(_stopRetryPause, clock ?? TimeProvider.System, cancellationToken).ConfigureAwait(false);
                killed = await Run(["kill-session", "-t", Target(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            }

            return killed.ExitCode == 0 || IsGone(killed.Error)
                ? Unit.Value
                : KernelErrors.Unavailable.With($"tmux could not end {host.Name}: {Short(killed.Error)}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return KernelErrors.Unavailable.With($"tmux did not answer while ending {host.Name}");
        }
    }

    /// <inheritdoc/>
    public ValueTask<bool?> Presence(HostRef host, CancellationToken cancellationToken) => Ask(host, noTmux: null, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<bool?> PresenceOrNoHost(HostRef host, CancellationToken cancellationToken) => Ask(host, noTmux: false, cancellationToken);

    private async ValueTask<bool?> Ask(HostRef host, bool? noTmux, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var asked = await Run(["has-session", "-t", Target(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            return asked.ExitCode == 0 ? true : IsGone(asked.Error) ? false : null;
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == 2 ? noTmux : null;   // 2: no such program
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static bool IsGone(string error) =>
        error.Contains("can't find session", StringComparison.Ordinal)
        || error.Contains("no server running", StringComparison.Ordinal)
        || (error.Contains("error connecting to", StringComparison.Ordinal)
            && (error.Contains("(No such file or directory)", StringComparison.Ordinal) || error.Contains("(Connection refused)", StringComparison.Ordinal)));   // a permission error is not "gone"
}
