using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Ending every session of this home (issue 6025): what a view shows, what this process tracks, and what really exists on the host.</summary>
internal sealed partial class Launcher
{
    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<(LaunchId Launch, bool Running)>> StopEvery(IReadOnlyCollection<LaunchId> known, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(known);
        var host = parts.HostFor(false);
        var asked = new HashSet<LaunchId>();
        HashSet<LaunchId> next = [.. known, .. await Here(host, cancellationToken).ConfigureAwait(false)];
        for (var round = 0; round < 2 && next.Count > 0; round++)   // why: a launch that began while the first round ran is found by the second
        {
            // Stop takes the launch's turn, so a launch in the middle of its start finishes it first and is ended then
            _ = await Task.WhenAll(next.Where(OnTmux).Select(launch => Interrupt(launch, cancellationToken))).ConfigureAwait(false);
            asked.UnionWith(next);
            next = [.. (await Here(host, cancellationToken).ConfigureAwait(false)).Where(launch => !asked.Contains(launch))];
        }

        var left = new List<(LaunchId Launch, bool Running)>();
        foreach (var launch in asked.Concat(next))
        {
            // why: only the host's own "it is gone" counts as ended. No answer (a timeout, a refused socket) is named as not checked, never as ended
            if (await host.PresenceOrNoHost(new HostRef(HostKind.Tmux, SessionName(launch)), cancellationToken).ConfigureAwait(false) is not false and var seen)
            {
                left.Add((launch, seen == true));
            }
        }

        return left;
    }

    // The launches of this home that are there now, whatever a view says: started here, starting here, or with this home's secret file and a session that the host does not call gone.
    private async ValueTask<IReadOnlyList<LaunchId>> Here(ISessionHost host, CancellationToken cancellationToken)
    {
        var here = _started.Keys.Concat(_starting.Keys).ToHashSet();
        if (!Directory.Exists(parts.Options.SecretsDirectory))
        {
            return [.. here];
        }

        // why: the secret's hash file is written by this home's launcher for each launch and removed with it, so a session of another home, or one a person named like a launch, has none here
        // A launch recorded as lost has its file renamed to .lost and kept for as long as its wrap may still run its agent (the lease), so it counts like any other
        foreach (var file in Directory.EnumerateFiles(parts.Options.SecretsDirectory).Where(static f => f.EndsWith(".hash", StringComparison.Ordinal) || f.EndsWith(".lost", StringComparison.Ordinal)))
        {
            if (LaunchId.TryFrom(Path.GetFileNameWithoutExtension(file), out var launch) && !here.Contains(launch)
                && await host.PresenceOrNoHost(new HostRef(HostKind.Tmux, SessionName(launch)), cancellationToken).ConfigureAwait(false) != false)
            {
                _ = here.Add(launch);
            }
        }

        return [.. here];
    }
}
