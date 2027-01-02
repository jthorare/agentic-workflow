using Aw.Sindri.Core.Ids;
namespace Aw.Sindri.Core.Launch;

/// <summary>
/// What <c lang="bash">sindri serve</c> does to the sessions on its host when it stops (issue 6025): it ends the ones it is told to end. Every other session goes on
/// without the process, under its wrap, for up to 30 minutes with no control plane answering (the wrap's lease); the next start watches it again.
/// </summary>
public interface ILaunchShutdown
{
    /// <summary>Ends the sessions of <paramref name="launches"/> on the Sindri-owned host and records each as ended. A launch that a process before this one started is ended too.</summary>
    /// <param name="launches">The launches to end; no other session is touched.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How many sessions were ended.</returns>
    public ValueTask<int> StopAll(IReadOnlyCollection<LaunchId> launches, CancellationToken cancellationToken);

    /// <summary>
    /// Ends every session of this home ('sindri stop --agents', or 'launch.keepOnStop: false'): the given launches, the ones this process started or is starting now (a launch in the middle of its
    /// start is waited for, then ended), and every launch of this home whose session the host still has, also when no view shows it yet. A session of another home, or one a person started on the
    /// same host, is not this home's launch and stays.
    /// </summary>
    /// <param name="known">The launches the caller knows to be live.</param>
    /// <param name="cancellationToken">Cancels the stops.</param>
    /// <returns>
    /// The launches that nobody saw end, empty when all ended: Running is true when the host still has the session, and false when the host could not be asked, so nobody knows. A launch
    /// recorded as lost counts like any other until the host says that its session is gone.
    /// </returns>
    public ValueTask<IReadOnlyList<(LaunchId Launch, bool Running)>> StopEvery(IReadOnlyCollection<LaunchId> known, CancellationToken cancellationToken);
}
