using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <content>The end of an idle session.</content>
public sealed partial class LaunchSessionEvents
{
    /// <summary>Ends an idle session only if it is still idle when everything the end needs is read: that takes seconds, and a message may arrive meanwhile.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="still">Asked last, right before the end is recorded.</param>
    /// <param name="cancellationToken">Cancels the wait or append.</param>
    /// <returns>True if this call ended the session.</returns>
    public async ValueTask<bool> EndIfIdle(LaunchId launch, Func<CancellationToken, ValueTask<bool>> still, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(still);
        using var turn = await liveness.Sessions.Turn(launch, cancellationToken).ConfigureAwait(false);
        return await Record(new SessionEnded(launch, SessionEndReason.Idle, ExitCode: null), still, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: true };
    }
}
