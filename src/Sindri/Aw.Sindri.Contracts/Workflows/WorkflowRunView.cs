using System.Text.Json;

namespace Aw.Sindri.Contracts.Workflows;

/// <summary>GET /sindri/workflow-runs/{run}: one run with what each of its nodes did.</summary>
/// <param name="Id">The run.</param>
/// <param name="Slug">The workflow.</param>
/// <param name="Revision">The revision it walked.</param>
/// <param name="Status">queued, running, waiting, succeeded, failed or cancelled (read as a string).</param>
/// <param name="Trigger">What started it, as the stored object ("kind", and its payload); kept raw.</param>
/// <param name="Outputs">Its outputs, or null while none.</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="ItemId">The item it works for, or null.</param>
/// <param name="StartedAt">When it was recorded.</param>
/// <param name="EndedAt">When it ended, or null while it has not.</param>
/// <param name="Nodes">The node runs, in the order served.</param>
/// <param name="TriggerKind">What started it in one word, the runs list's word (manual, cli, agent, schedule, ...); null from an older Sindri (#3683).</param>
/// <param name="Tokens">What the run used against its token budget (#3805); null from a Sindri that doesn't serve it.</param>
/// <param name="Subject">The key and title of the card the run is about, or null (#6443).</param>
public sealed record WorkflowRunView(
    string Id,
    string Slug,
    int Revision,
    string Status,
    JsonElement? Trigger,
    JsonElement? Outputs,
    string? Error,
    string? ItemId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<NodeRunView> Nodes,
    string? TriggerKind = null,
    WorkflowRunTokens? Tokens = null,
    string? Subject = null)
{
    /// <summary>How the run says it ended, or null when it doesn't say or the Sindri is older than the field.</summary>
    public RunOutcomeView? Outcome { get; init; }

    /// <inheritdoc />
    public override string ToString() => "WorkflowRunView(hidden)";
}
