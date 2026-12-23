using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.ArmWorkflowTimer;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/workflow-runs/{run}/timers.</summary>
/// <param name="Note">What the agent is told when the timer fires.</param>
/// <param name="Key">The idempotency key.</param>
/// <param name="Delay">How long from now.</param>
/// <param name="At">Or a time with a zone.</param>
/// <param name="Node">The node; the caller's own when left out.</param>
/// <param name="Item">The item inside a 'for_each'.</param>
internal sealed record ArmWorkflowTimerBody(string? Note, string? Key, string? Delay = null, string? At = null, string? Node = null, int? Item = null)
{
    internal ArmWorkflowTimerRequest For(WorkflowRunId run, CallerContext? caller) =>
        new(run, Node, Item, Delay, At, Note ?? string.Empty, Key ?? string.Empty, caller?.Actor ?? "owner", caller?.Launch);
}
