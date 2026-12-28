using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>
/// An agent Step's session from the ledger (engine P8 D3, D9): 'session.ended:&lt;launch&gt;' says it ended, and the latest
/// 'session.usage:&lt;launch&gt;:&lt;n&gt;' sample says what it spent (samples are cumulative). The item the launch belongs to comes from the 'launches' view,
/// so each read scans only that item's session events. A launch the view doesn't know is live with no spend.
/// </summary>
/// <param name="views">The launches view, for the launch's item.</param>
/// <param name="ledger">The ledger, read-only.</param>
/// <param name="events">Reads a payload.</param>
internal sealed class LedgerAgentSessions(ILaunchViews views, ILedgerReader ledger, EventFactory events) : IAgentSessions
{
    private const int Page = 500;
    private const string IdleDetail = "agent-stalled: the agent sat idle at its prompt with no report (its turn ended, or an API error stopped it and its one re-prompt got no answer; fix: take the Step over, or send it again)";

    public async ValueTask<Result<AgentSessionState>> Watch(LaunchId launch, CancellationToken cancellationToken)
    {
        var sessions = await Session(launch, cancellationToken).ConfigureAwait(false);
        if (sessions.IsError)
        {
            return sessions.Error;
        }

        var ended = sessions.Value.FirstOrDefault(static e => e.Envelope.Type == EventTypes.SessionEnded);
        if (ended is null)
        {
            return AgentSessionState.Live;
        }

        var payload = events.Payload<SessionEnded>(ended);
        return payload.IsError ? payload.Error : State(payload.Value) with { Terminal = payload.Value.Terminal };
    }

    private static AgentSessionState State(SessionEnded ended) =>
        ended.Reason switch
        {
            SessionEndReason.Exit => new AgentSessionState(AgentSessionEnd.Exit, ended.ExitCode),
            SessionEndReason.Lost => new AgentSessionState(AgentSessionEnd.Lost, ended.ExitCode),
            SessionEndReason.Interrupted => new AgentSessionState(AgentSessionEnd.Interrupted),
            SessionEndReason.Stopped => new AgentSessionState(AgentSessionEnd.Stopped),
            SessionEndReason.Idle => new AgentSessionState(AgentSessionEnd.Idle, ExitCode: null, IdleDetail),
            SessionEndReason.Limit when ended is { Kind: { } kind, Limit: { } limit, Peak: { } peak } =>
                new AgentSessionState(AgentSessionEnd.Limit, ExitCode: null, Of(kind, limit, peak).Detail, Refused: false, Of(kind, limit, peak)),
            SessionEndReason.Limit => throw new InvalidOperationException("the ledger holds session.ended reason Limit without its kind, limit and peak"),
            _ => throw new InvalidOperationException($"the ledger holds session.ended reason {ended.Reason}, which this build does not know"),
        };

    private static AgentSessionLimit Of(LimitKind kind, long limit, long peak) =>
        new(kind switch { LimitKind.Memory => AgentLimitKind.Memory, LimitKind.Wall => AgentLimitKind.Wall, _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a limit this build knows") }, limit, peak);

    public async ValueTask<Result<long>> Usage(LaunchId launch, CancellationToken cancellationToken)
    {
        var sessions = await Session(launch, cancellationToken).ConfigureAwait(false);
        if (sessions.IsError)
        {
            return sessions.Error;
        }

        var latest = 0L;
        var sample = 0;
        foreach (var recorded in sessions.Value.Where(static e => e.Envelope.Type == EventTypes.SessionUsage))
        {
            var payload = events.Payload<SessionUsage>(recorded);
            if (payload.IsError)
            {
                return payload.Error;
            }

            if (payload.Value.Sample > sample)
            {
                (sample, latest) = (payload.Value.Sample, CacheReadWeight.Weighted(payload.Value.InputTokens, payload.Value.OutputTokens, payload.Value.CacheReadTokens));
            }
        }

        return latest;
    }

    /// <summary>The launch's 'session.ended' and 'session.usage' events, oldest first: the item's session events whose key names the launch.</summary>
    private async ValueTask<Result<IReadOnlyList<LedgerEvent>>> Session(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await views.Get(launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        if (row.Value is not { } known)
        {
            return Array.Empty<LedgerEvent>();
        }

        var filter = new LedgerFilter(TypeFilter.Parse($"{EventTypes.SessionEnded},{EventTypes.SessionUsage}").Value, known.Item);
        var mine = new List<LedgerEvent>();
        var cursor = 0L;
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        while (head.IsSuccess && cursor < head.Value)
        {
            var scan = await ledger.Scan(cursor, Page, filter, cancellationToken).ConfigureAwait(false);
            if (scan.IsError)
            {
                return scan.Error;
            }

            mine.AddRange(scan.Value.Events.Where(e => IsOf(e.IdempotencyKey, launch)));
            if (scan.Value.ScannedTo <= cursor)
            {
                break;
            }

            cursor = scan.Value.ScannedTo;
        }

        return head.IsError ? head.Error : mine;
    }

    private static bool IsOf(string key, LaunchId launch) =>
        string.Equals(key, $"{EventTypes.SessionEnded}:{launch.Value}", StringComparison.Ordinal)
        || key.StartsWith($"{EventTypes.SessionUsage}:{launch.Value}:", StringComparison.Ordinal);
}
