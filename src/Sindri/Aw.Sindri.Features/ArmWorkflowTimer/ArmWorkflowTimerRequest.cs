using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.ArmWorkflowTimer;

/// <summary>Arms an agent timer on a 'run_agent' node (issue 5555). Exactly one of the delay and the time.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The node, or null to take the calling launch's.</param>
/// <param name="Item">The item's position inside a 'for_each', 0 or null outside one.</param>
/// <param name="Delay">How long from now, such as '+30m'.</param>
/// <param name="At">A time with a zone, such as '2026-12-20T09:00:00Z'.</param>
/// <param name="Note">What the agent is told when it fires.</param>
/// <param name="Key">The idempotency key: the same node and key give the same timer.</param>
/// <param name="By">Who arms it.</param>
/// <param name="Caller">The launch of the calling session, or null.</param>
internal sealed record ArmWorkflowTimerRequest(WorkflowRunId Run, string? Node, int? Item, string? Delay, string? At, string Note, string Key, string By, LaunchId? Caller)
    : ICommand<ArmWorkflowTimerResponse>;
