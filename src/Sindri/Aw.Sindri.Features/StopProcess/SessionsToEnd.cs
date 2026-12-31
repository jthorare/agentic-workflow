using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>
/// Which sessions a stop of Sindri ends (issue 6025, <see cref="LaunchRules.EndsOnStop"/>): the sandboxed ones, and all of them for <c lang="bash">sindri stop --agents</c> or
/// under the profile's 'launch.keepOnStop: false'. It reads the 'launches' view, so a launch that a process before this one started is named too.
/// </summary>
/// <param name="reader">Reads the launches.</param>
/// <param name="profiles">The live profile.</param>
/// <param name="liveness">The launches this process tracks: what "all" means when the view can't be read.</param>
internal sealed class SessionsToEnd(IViewReader reader, IApprovedProfile profiles, LaunchLiveness liveness)
{
    /// <summary>The launches whose sessions this stop ends.</summary>
    /// <param name="agents">True when the stop asked for the agents to end.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The launches, in no set order. With no readable view: every tracked launch when all of them end, otherwise none (a sandboxed session then goes on until the next start finds it).</returns>
    public async ValueTask<IReadOnlyCollection<LaunchId>> For(bool agents, CancellationToken cancellationToken) => (await Pick(agents, cancellationToken).ConfigureAwait(false)).Launches;

    /// <summary>The launches this stop ends, and whether it ends every session of this home.</summary>
    /// <param name="agents">True when the stop asked for the agents to end.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The launches the view shows, and Every when the stop ends all: then the launcher adds what no view shows yet.</returns>
    public async ValueTask<(IReadOnlyCollection<LaunchId> Launches, bool Every)> Pick(bool agents, CancellationToken cancellationToken)
    {
        var profile = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var keep = profile.IsSuccess ? profile.Value?.Profile.Launch?.KeepOnStop : null;   // a profile that can't be read keeps the sessions: their wraps' lease bounds them
        var rows = await reader.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var every = agents || keep == false;
        if (rows.IsError)
        {
            return (every ? liveness.Active() : [], every);
        }

        return ([.. rows.Value.Where(row => LaunchRules.EndsOnStop(row, agents, keep)).Select(static row => row.Id)], every);
    }

    /// <summary>
    /// For each live launch: why a plain stop of Sindri ends its session, or null when the stop keeps it (issue 6025). A launch that no row names is not in the answer: nobody knows whether it
    /// runs in a sandbox. A view that can't be read answers nothing, so every session counts as not known.
    /// </summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The live launches with the reason, in words for a person.</returns>
    public async ValueTask<IReadOnlyDictionary<LaunchId, string?>> WhyEnded(CancellationToken cancellationToken)
    {
        var profile = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var keep = profile.IsSuccess ? profile.Value?.Profile.Launch?.KeepOnStop : null;
        var rows = await reader.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var live = rows.IsError ? [] : rows.Value.Where(static row => row.Live);
        return live.ToDictionary(static row => row.Id, row => keep == false ? "launch.keepOnStop is false" : row.Sandbox is not null ? "it runs in a sandbox" : null);
    }

    /// <summary>Ends the sessions this stop ends.</summary>
    /// <param name="agents">True when the stop asked for the agents to end.</param>
    /// <param name="launches">Ends them.</param>
    /// <param name="cancellationToken">Cancels the stops.</param>
    /// <returns>When the stop ends every session: the launches whose session is still there. Otherwise empty.</returns>
    public async ValueTask<IReadOnlyList<(LaunchId Launch, bool Running)>> End(bool agents, ILaunchShutdown launches, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launches);
        var (which, every) = await Pick(agents, cancellationToken).ConfigureAwait(false);
        if (every)
        {
            return await launches.StopEvery(which, cancellationToken).ConfigureAwait(false);
        }

        _ = which.Count == 0 ? 0 : await launches.StopAll(which, cancellationToken).ConfigureAwait(false);
        return [];
    }
}
