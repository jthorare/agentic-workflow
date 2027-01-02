using System.ComponentModel;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

// Ending a session and what it started: kill-session, where a session that is already gone counts as stopped and an unknown failure does not.
internal sealed partial class TmuxSessionHost
{
    private static readonly TimeSpan _stopRetryPause = TimeSpan.FromMilliseconds(100);
    // why: one deadline for a whole stop, inside the 20 s that shutdown gives all stops: up to 5 s to collect, the kill, and what is left for the end
    private static readonly TimeSpan _stopBudget = TimeSpan.FromSeconds(16);
    private static readonly TimeSpan _leastEnd = TimeSpan.FromSeconds(2);

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Stop(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var from = _clock.GetTimestamp();
            var tree = await Processes(host.Name, Target(host), cancellationToken).ConfigureAwait(false);
            var refused = false;
            try
            {
                (var killed, refused) = await KillSession(host, cancellationToken).ConfigureAwait(false);
                return killed;
            }
            finally
            {
                // why: a kill that was cancelled or timed out may still happen, and the next stop would find no panes to collect from
                if (tree is not null && !refused)
                {
                    await End(tree, host.Name, from).ConfigureAwait(false);
                }
            }
        }
        catch (Win32Exception)
        {
            return Unit.Value;   // no tmux, so no session to end
        }
    }

    private async Task End(SessionProcessTree tree, string name, long from)
    {
        var left = _stopBudget - _clock.GetElapsedTime(from);
        if (!await tree.End(left > _leastEnd ? left : _leastEnd).ConfigureAwait(false))
        {
            Warn($"processes of {name} may still run after it was ended");
        }

        WarnOfOrphans(tree, name);
        if (tree.Unread > 0)
        {
            Warn(string.Create(CultureInfo.InvariantCulture, $"{tree.Unread} processes of {name} could not be read and were left running, with what they started"));
        }
    }

    // Refused: tmux answered and did not end the session, so what runs in it is left alone.
    private async ValueTask<(Result<Unit> Result, bool Refused)> KillSession(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var killed = await Run(["kill-session", "-t", Target(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            if (killed.ExitCode != 0 && !IsGone(killed.Error))
            {
                // why (#3434): a server that is exiting (its last session just ended) answers "server exited unexpectedly" or "no current target";
                // asked once more it says "no server running". Only that second answer decides, so an unknown text is never taken as "gone".
                await Task.Delay(_stopRetryPause, _clock, cancellationToken).ConfigureAwait(false);
                killed = await Run(["kill-session", "-t", Target(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            }

            return killed.ExitCode == 0 || IsGone(killed.Error)
                ? (Unit.Value, false)
                : (KernelErrors.Unavailable.With($"tmux could not end {host.Name}: {Short(killed.Error)}"), true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (KernelErrors.Unavailable.With($"tmux did not answer while ending {host.Name}"), false);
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
