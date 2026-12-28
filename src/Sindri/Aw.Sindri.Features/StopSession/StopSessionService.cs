using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.StopSession;

/// <summary>Stops one agent for a person: it asks the agent to end, waits a moment, then ends its terminal and what still runs in it.</summary>
/// <param name="sessions">Finds the agent that may be stopped.</param>
/// <param name="processes">Asks the agent's own process.</param>
/// <param name="launcher">Ends the terminal and records the end.</param>
/// <param name="liveness">Marks the stop as a person's, so the end is recorded as stopped whoever reports it first.</param>
/// <param name="callers">The caller.</param>
/// <param name="clock">The wait.</param>
internal sealed class StopSessionService(StoppableSessions sessions, IAgentProcesses processes, ILauncher launcher, LaunchLiveness liveness, ICallerContextAccessor callers, TimeProvider clock)
    : IService<StopSessionRequest, StopSessionResponse>
{
    /// <summary>How long the agent may take to end by itself.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);

    public async ValueTask<Result<StopSessionResponse>> Handle(StopSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "stopping an agent") is { } refused)
        {
            return refused;
        }

        var found = await sessions.Find(request.Ref, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is { } agent
            ? await Stop(agent.Session, agent.Launch).ConfigureAwait(false)
            : new StopSessionResponse(StopSessionResponse.Gone);
    }

    // why: no caller's token from here on: a window that closes must not leave an agent half stopped
    private async ValueTask<Result<StopSessionResponse>> Stop(ObservedSession session, LaunchId launch)
    {
        liveness.Stopping(launch, stopping: true);
        processes.AskToEnd(session.Pid, session.StartTicks, CancellationToken.None);
        await Gone(session).ConfigureAwait(false);

        var stopped = await launcher.Stop(launch, CancellationToken.None).ConfigureAwait(false);
        if (stopped.IsError)
        {
            liveness.Stopping(launch, stopping: false);
            return SindriErrors.SessionNotStopped.With($"Its terminal could not be ended: {stopped.Error.Message}");
        }

        return Runs(session)
            ? SindriErrors.SessionNotStopped.With("The agent was told to end and still runs (fix: end it in its own terminal)")
            : new StopSessionResponse(StopSessionResponse.Ended);
    }

    private async ValueTask Gone(ObservedSession session)
    {
        var from = clock.GetTimestamp();
        while (Runs(session) && clock.GetElapsedTime(from) < Patience)
        {
            await Task.Delay(_poll, clock, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private bool Runs(ObservedSession session) => processes.Runs(session.Pid, session.StartTicks, CancellationToken.None);
}
