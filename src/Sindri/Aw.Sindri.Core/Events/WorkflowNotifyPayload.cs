using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The 'workflow.notify' payload (issue 2258, PR 6): a 'notify' node posted a note, which waits as a needs-you row until the owner opens the run or dismisses it, or the run is cancelled.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The notify node.</param>
/// <param name="Title">What the row says.</param>
/// <param name="Body">More text, or null.</param>
/// <param name="By">Who posted it, as the envelope's actor reads.</param>
/// <param name="Quiet">True when the owner opted this note in to quiet when it was posted (issue 5255): it raises no row and stays in the ledger and on its run. Left out when false, so earlier events keep their shape.</param>
public sealed record WorkflowNotifyPayload(WorkflowRunId Run, NodeId Node, string Title, string? Body, string By,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Quiet = false)
{
    /// <summary>True when Sindri wrote this because an agent step waits for its own background command (issue 6245), not a 'notify' node. Its row has its own id and leaves when the wait does. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Waiting { get; init; }

    /// <summary>The 'for_each' item, counted from 1: the 'notify' node's for its note, the waiting agent's for a waiting line. 0, and left out, outside a loop or when the launch does not name one (issue 6368).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Item { get; init; }
}
