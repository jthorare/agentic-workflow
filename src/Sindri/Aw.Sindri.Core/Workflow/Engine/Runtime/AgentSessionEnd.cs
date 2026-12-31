namespace Aw.Sindri.Core.Workflow.Engine.Runtime;

/// <summary>How an agent Step's session ended, as the watch reports it (engine P8 D3).</summary>
public enum AgentSessionEnd
{
    /// <summary>The agent exited and 'session wrap' reported it.</summary>
    Exit = 1,

    /// <summary>No heartbeat for 120 s.</summary>
    Lost = 2,

    /// <summary>The agent sat idle at its prompt with no report: its turn ended and nothing happened for 120 s, or an API error stopped it and its one re-prompt got no answer.</summary>
    Idle = 3,

    /// <summary>A sandbox limit killed it ('session.ended' with the reason limit): the Step fails with 'limit' and is never auto-retried.</summary>
    Limit = 4,

    /// <summary>Sindri ended the session because it was stopping: not a missing heartbeat and not the agent's own exit.</summary>
    Interrupted = 5,

    /// <summary>The agent's subscription ran out mid-turn: its StopFailure hook named a usage or billing limit. The session is still open; a 'run_agent' node continues the work on another agent.</summary>
    UsageLimit = 6,

    /// <summary>A person or an agent asked for a 'run_agent' or 'run_skill' node to continue on another agent. The session is still open.</summary>
    SwitchRequested = 7,

    /// <summary>The proxy refused the stream because its quota could not be verified. No automatic retry.</summary>
    QuotaUnknown = 8,

    /// <summary>The idle sweep ended this session and the live profile permits a continuation.</summary>
    Stalled = 9,
}
