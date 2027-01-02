using Aw.Redaction;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// What 'WatchAgentNode' does (PR 7): polls the session every <see cref="AgentRuntimeOptions.PollInterval"/> and heartbeats, so a cancel reaches it and a worker restart attaches again to the same
/// session. It returns when the session has ended, with the report the engine refused it for when there was one.
/// </summary>
/// <param name="sessions">The session's state.</param>
/// <param name="options">The poll interval.</param>
/// <param name="refusals">Why a session was ended for a refused report.</param>
/// <param name="signals">A session out of usage, or asked to switch, stays open, so only this says so. Null skips the check.</param>
internal sealed class AgentSessionWatch(IAgentSessions sessions, AgentRuntimeOptions options, ReportRefusals refusals, AgentSwitchSignals? signals = null)
{
    /// <summary>Waits for the launch's session to end (an exit, or no heartbeat for 120 s) or to stop on a usage limit.</summary>
    /// <param name="id">The launch.</param>
    /// <param name="heartbeat">Tells Temporal the wait is alive.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>How it ended.</returns>
    public async Task<AgentSessionState> Watch(LaunchId id, Action heartbeat, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heartbeat);
        using var timer = new PeriodicTimer(options.PollInterval);
        var first = true;
        while (true)
        {
            heartbeat();
            var state = await sessions.Watch(id, cancellationToken).ConfigureAwait(false);
            if (state.IsError)
            {
                throw new ApplicationFailureException($"{state.Error.Code}: {state.Error.Message}");   // retried: the facts could not be read this time
            }

            if (!state.Value.IsLive)
            {
                var found = first ? state.Value with { FoundEnded = true } : state.Value;
                return await Ended(id, found, cancellationToken).ConfigureAwait(false);
            }

            if (signals is not null && await signals.Check(id, cancellationToken).ConfigureAwait(false) is { } why)
            {
                // why: read before the request is looked at again, so a pick taken back never becomes a switch to the other agent
                var pick = signals.Picked(id);
                if (!signals.TakenBack(id, why))
                {
                    return new AgentSessionState(why) { Pick = pick };
                }
            }

            first = false;
            _ = await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<AgentSessionState> Ended(LaunchId id, AgentSessionState found, CancellationToken cancellationToken)
    {
        if (refusals.Take(id) is { } refusal)
        {
            return found with { Detail = Redactor.Default.Scrub(refusal).Text, Refused = true };
        }

        // The proxy can refuse the final request just before the CLI exits between polls.
        if (signals?.QuotaRefused(id) == true)
        {
            return found with { EndedAs = AgentSessionEnd.QuotaUnknown };
        }

        // The idle sweep already excluded live tools, background work and a human takeover.
        return found.EndedAs == AgentSessionEnd.Idle && signals is not null && await signals.MaySwitch(cancellationToken).ConfigureAwait(false)
            ? found with { EndedAs = AgentSessionEnd.Stalled }
            : found;
    }
}
