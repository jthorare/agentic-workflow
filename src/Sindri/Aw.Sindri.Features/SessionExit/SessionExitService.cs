using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.SessionExit;

/// <summary>
/// The agent's exit (API spec §8.1): checks the launch secret, records the session id the call carries (before the end), appends 'session.ended' with
/// reason exit and the code (or reason limit with the limit, kind and peaks when wrap killed the agent for one), after one final usage sample (spec E1-I3), and deletes the launch's hash and per-launch files, so a late call from a dead launch can't validate.
/// </summary>
/// <param name="session">The session events and the secret check.</param>
/// <param name="sampler">Takes the final usage sample.</param>
/// <param name="terminal">Reads the terminal of an agent that failed, while its wrapper still waits for this answer.</param>
/// <param name="runs">Says whether a graph run started the launch; only such a session keeps its terminal.</param>
/// <param name="clock">Waits between asks of <paramref name="runs"/>.</param>
internal sealed class SessionExitService(LaunchSessionEvents session, ISessionUsageSampler sampler, ILaunchTerminal terminal, IGraphLaunchRuns runs, TimeProvider clock)
    : IService<SessionExitRequest, SessionExitResponse>
{
    private const int RunLookups = 5;
    private static readonly TimeSpan _runLookupWait = TimeSpan.FromMilliseconds(200);

    public async ValueTask<Result<SessionExitResponse>> Handle(SessionExitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ended = request.Limit is { } limit
            ? SessionEnded.Limited(request.LaunchId, limit)
            : new SessionEnded(request.LaunchId, SessionEndReason.Exit, request.ExitCode) { TerminalClosed = request.TerminalClosed };
        // why: the wrapper is still the pane's process while it waits for this answer, so the terminal is still there; after the answer it is gone within a second (issue 6168)
        if ((request.Limit is not null || request.ExitCode != 0) && await IsStep(request.LaunchId, cancellationToken).ConfigureAwait(false))
        {
            ended = ended with { Terminal = await terminal.Tail(request.LaunchId, cancellationToken).ConfigureAwait(false) };
        }

        var result = await session.Exit(ended, request.Secret, request.SessionId, sampler, cancellationToken).ConfigureAwait(false);
        return result.IsError ? result.Error : new SessionExitResponse(request.LaunchId);
    }

    // why: the event stays in the ledger for good, so the terminal of the Mate or of a session the owner opened never goes there. An agent that exits at once can beat the
    // row that names its run, so an unknown answer is asked again (the session waits for this one anyway) and then counts as no step.
    private async ValueTask<bool> IsStep(LaunchId launch, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var run = await runs.RunOf(launch, cancellationToken).ConfigureAwait(false);
            if (run.IsSuccess || attempt == RunLookups)
            {
                return run is { IsSuccess: true, Value: not null };
            }

            await Task.Delay(_runLookupWait, clock, cancellationToken).ConfigureAwait(false);
        }
    }
}
