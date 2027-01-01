using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What one block execution gave the walk; a block that fails is an outcome, not an activity failure, so the workflow applies the node's 'onFailure'.</summary>
/// <param name="Status">Succeeded or Failed.</param>
/// <param name="Input">The interpolated config as JSON.</param>
/// <param name="Output">The block's outputs as JSON, or what a failed block left through BlockContext.LeaveFailureOutput, or null.</param>
/// <param name="Taken">The outputs an edge may leave by.</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="Raw">The scrubbed raw model text a failed prompt step left through BlockContext.LeaveRaw, or null.</param>
/// <param name="Fenced">True when a test run already decided what a 'wait' or 'ask_owner' node does, so the walk parks on nothing.</param>
/// <param name="Truncated">True when <see cref="StoredJson.Fit"/> cut the output; a cut input never sets it (#3896). The node row keeps the flag the store would have set.</param>
/// <param name="Tokens">The tokens the node used (a prompt's model calls, a run_agent's session), which the run's token budget counts (#3805); 0 in a history written before it.</param>
internal sealed record GraphBlockOutcome(NodeRunStatus Status, string? Input, string? Output, IReadOnlyList<string> Taken, string? Error, string? Raw = null, bool Truncated = false, bool Fenced = false, long Tokens = 0);
