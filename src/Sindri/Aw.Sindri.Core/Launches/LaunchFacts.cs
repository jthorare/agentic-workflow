using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Launches;

/// <summary>The launch steps, sandboxes and names behind the sessions a read shows: one place for the three, so a reader needs one dependency.</summary>
/// <param name="launches">The 'launches' view.</param>
/// <param name="sandboxes">Reads a launch's sandbox.</param>
/// <param name="views">The views with the runs and the cards.</param>
/// <param name="scrubber">Cleans a name before it is shown.</param>
/// <param name="files">The launch marker files, which say that a session left work running.</param>
public sealed class LaunchFacts(ILaunchViews launches, ISessionSandboxes sandboxes, IViewReader views, ITextScrubber scrubber, ILaunchFiles files)
{
    /// <summary>The row of a live session, with <see cref="SessionRow.BackgroundSince"/> when it is idle and work of its own still runs.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The row.</returns>
    public SessionRow WithOwnWork(SessionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row is { State: SessionState.Idle, LaunchId: { } launch } ? row with { BackgroundSince = files.OwnWorkSince(launch) } : row;
    }

    /// <summary><see cref="LaunchSteps.Of"/>.</summary>
    /// <param name="ids">The launches the sessions about to be served name.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The steps by launch id.</returns>
    public ValueTask<IReadOnlyDictionary<LaunchId, LaunchStep>> Steps(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSteps.Of(launches, ids, cancellationToken);

    /// <summary><see cref="LaunchSandboxes.Of"/>.</summary>
    /// <param name="ids">The launches the sessions about to be served name.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The sandboxes by launch id.</returns>
    public ValueTask<IReadOnlyDictionary<LaunchId, SessionSandbox>> Sandboxes(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSandboxes.Of(launches, sandboxes, ids, cancellationToken);

    /// <summary>Resolves the card of a directly launched or linked session.</summary>
    public ValueTask<SessionRow> WithCard(SessionRow row, CancellationToken cancellationToken) =>
        LaunchNames.WithCard(views, scrubber, row, cancellationToken);

    /// <summary><see cref="LaunchNames.Of"/>.</summary>
    /// <param name="steps">The steps of those launches.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The names by launch id.</returns>
    public ValueTask<IReadOnlyDictionary<LaunchId, string>> Names(IReadOnlyDictionary<LaunchId, LaunchStep> steps, CancellationToken cancellationToken) =>
        LaunchNames.Of(views, scrubber, steps, cancellationToken);
}
