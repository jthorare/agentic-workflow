namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The body of POST /sindri/workflow-runs/{run}/timers.</summary>
/// <param name="Note">What the agent is told when the timer fires.</param>
/// <param name="Key">The idempotency key.</param>
/// <param name="Delay">How long from now.</param>
/// <param name="At">Or a time with a zone.</param>
/// <param name="Node">The node; the caller's own when left out.</param>
/// <param name="Item">The item inside a 'for_each'.</param>
public sealed record ArmWorkflowTimerBody(string? Note, string? Key, string? Delay = null, string? At = null, string? Node = null, int? Item = null)
{
    /// <inheritdoc />
    public override string ToString() => "ArmWorkflowTimerBody(hidden)";
}
