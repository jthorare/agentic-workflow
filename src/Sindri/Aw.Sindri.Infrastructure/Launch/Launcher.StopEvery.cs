using Aw.Sindri.Core.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Ending every session of this home (issue 6025): what a view shows, what this process tracks, and what really exists on the host.</summary>
internal sealed partial class Launcher
{
    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<LaunchId>> StopEvery(IReadOnlyCollection<LaunchId> known, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(known);
        _ = await StopAll(known, cancellationToken).ConfigureAwait(false);   // RED PROOF ONLY: the repair taken out, the stop as it was at c3671523a0
        return [];
    }

    // The launches of this home that are there now, whatever a view says: started here, starting here, or with this home's secret file and a session on the host.
    internal async ValueTask<IReadOnlyList<LaunchId>> Here(ISessionHost host, CancellationToken cancellationToken)
    {
        var here = _started.Keys.Concat(_starting.Keys).ToHashSet();
        if (!Directory.Exists(parts.Options.SecretsDirectory))
        {
            return [.. here];
        }

        // why: the secret's hash file is written by this home's launcher for each launch and removed with it, so a session of another home, or one a person named like a launch, has none here
        foreach (var file in Directory.EnumerateFiles(parts.Options.SecretsDirectory, "*.hash"))
        {
            if (LaunchId.TryFrom(Path.GetFileNameWithoutExtension(file), out var launch) && !here.Contains(launch)
                && await host.PresenceOrNoHost(new HostRef(HostKind.Tmux, SessionName(launch)), cancellationToken).ConfigureAwait(false) == true)
            {
                _ = here.Add(launch);
            }
        }

        return [.. here];
    }
}
