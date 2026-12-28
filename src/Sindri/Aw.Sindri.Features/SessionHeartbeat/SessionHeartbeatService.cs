using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SessionHeartbeat;

/// <summary>
/// The session's heartbeat (API spec §8.1): checks the launch secret, starts the 120 s clock again and, the first time a heartbeat carries the agent's own
/// session id, records it as 'launch.session-reported'.
/// </summary>
/// <param name="session">The session events and the secret check.</param>
/// <param name="revival">Records that a lost launch still beats.</param>
internal sealed class SessionHeartbeatService(LaunchSessionEvents session, LaunchRevival revival) : IService<SessionHeartbeatRequest, SessionHeartbeatResponse>
{
    public async ValueTask<Result<SessionHeartbeatResponse>> Handle(SessionHeartbeatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var beat = await session.Beat(request.LaunchId, request.Secret, request.SessionId, cancellationToken).ConfigureAwait(false);
        if (beat.IsError)
        {
            await revival.Refused(request.LaunchId, request.Secret, cancellationToken).ConfigureAwait(false);
        }

        return beat.IsError ? beat.Error : new SessionHeartbeatResponse(request.LaunchId);
    }
}
