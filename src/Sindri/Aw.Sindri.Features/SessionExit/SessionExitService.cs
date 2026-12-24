using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SessionExit;

/// <summary>
/// The agent's exit (API spec §8.1): checks the launch secret, records the session id the call carries (before the end), appends 'session.ended' with
/// reason exit and the code (or reason limit with the limit, kind and peaks when wrap killed the agent for one), after one final usage sample (spec E1-I3), and deletes the launch's hash and per-launch files, so a late call from a dead launch can't validate.
/// </summary>
/// <param name="session">The session events and the secret check.</param>
/// <param name="sampler">Takes the final usage sample.</param>
/// <param name="terminal">Reads the terminal of an agent that failed, while its wrapper still waits for this answer.</param>
internal sealed class SessionExitService(LaunchSessionEvents session, ISessionUsageSampler sampler, ILaunchTerminal terminal) : IService<SessionExitRequest, SessionExitResponse>
{
    public async ValueTask<Result<SessionExitResponse>> Handle(SessionExitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = terminal;   // red stub: read in the next commit
        var ended = request.Limit is { } limit
            ? SessionEnded.Limited(request.LaunchId, limit)
            : new SessionEnded(request.LaunchId, SessionEndReason.Exit, request.ExitCode);
        var result = await session.Exit(ended, request.Secret, request.SessionId, sampler, cancellationToken).ConfigureAwait(false);
        return result.IsError ? result.Error : new SessionExitResponse(request.LaunchId);
    }
}
