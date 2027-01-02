namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>How the wait for a 'run_agent' node ended (PR 7): the checked outputs of a report or a recovery, or why the node failed.</summary>
/// <param name="Outputs">The checked values of the declared outputs as a JSON object; null when the node failed.</param>
/// <param name="Failure">Why the node failed, led by its reason ('exit', 'lost', 'idle', 'limit', 'timeout'); null when it completed.</param>
/// <param name="Continuable">True when the session is to be closed for a switch and left no outputs: the node may continue on another agent.</param>
/// <param name="Left">With <paramref name="Continuable"/>, what was left of the node's timeout.</param>
/// <param name="FailureOutput">What the agent produced before the node failed, as the JSON the failed node run stores (its last refused report, its declared output files); null when it left nothing.</param>
internal sealed record AgentNodeEnding(string? Outputs, string? Failure, string? FailureOutput = null, bool Continuable = false, TimeSpan Left = default)
{
    /// <summary>The session ended with a timer pending (issue 5555): the node stays open.</summary>
    public bool Park { get; init; }

    public bool Stalled { get; init; }

    /// <summary>When the node may continue, the agent and model a person picked for the continuation, or null.</summary>
    public Core.Launch.SwitchPick? Pick { get; init; }

    /// <summary>The last lines of a failed agent's terminal: untrusted text, shown and never fed to a prompt (issue 6168).</summary>
    public string? Terminal { get; init; }
}
