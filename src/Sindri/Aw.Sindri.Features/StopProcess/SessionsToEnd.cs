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
    public async ValueTask<IReadOnlyCollection<LaunchId>> For(bool agents, CancellationToken cancellationToken)
    {
        var profile = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var keep = profile.IsSuccess ? profile.Value?.Profile.Launch?.KeepOnStop : null;   // a profile that can't be read keeps the sessions: their wraps' lease bounds them
        var rows = await reader.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return agents || keep == false ? liveness.Active() : [];
        }

        return [.. rows.Value.Where(row => LaunchRules.EndsOnStop(row, agents, keep)).Select(static row => row.Id)];
    }
}
