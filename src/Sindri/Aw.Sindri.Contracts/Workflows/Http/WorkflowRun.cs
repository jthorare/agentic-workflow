using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One run of one workflow revision (table 'workflow_run').</summary>
/// <param name="Id">'&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;'; also the Temporal workflow id.</param>
/// <param name="WorkflowId">The workflow.</param>
/// <param name="Revision">The revision the run walks.</param>
/// <param name="Trigger">What started it, as JSON ('{"kind":"manual"}').</param>
/// <param name="Status">Where it stands.</param>
/// <param name="Outputs">Its outputs as JSON, or null while none: when it succeeded, an object keyed by node id with each succeeded node's outputs (an array per item for a for_each body node, its own output for a collect).</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="ItemId">The item it works for, or null.</param>
/// <param name="StartedAt">When the run was recorded.</param>
/// <param name="EndedAt">When it reached a final status, or null.</param>
/// <param name="SeenAt">When the owner first opened the run after it failed, or null while unseen (and for a run that has not failed).</param>
/// <param name="Mode">Live, or a test run that records every write instead of making it (spec 2026-11-12 §3.2).</param>
/// <param name="TestOptions">How a test ran (with model, with agents, the pinned nodes) as JSON; null for a live run.</param>
public sealed record WorkflowRun(
    WorkflowRunId Id,
    WorkflowId WorkflowId,
    int Revision,
    string Trigger,
    WorkflowRunStatus Status,
    string? Outputs,
    string? Error,
    ItemId? ItemId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string Mode = WorkflowRunMode.Live,
    string? TestOptions = null,
    DateTimeOffset? SeenAt = null);
