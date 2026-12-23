using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The 'workflow.notes.cleared' payload (issue 5368): the owner opened a run or dismissed its notes, so its 'notify' rows leave Needs you. It is an event so a views rebuild clears them again.</summary>
/// <param name="Run">The run.</param>
/// <param name="Through">The ledger sequence of the newest note the owner could see; a note posted after it stays.</param>
/// <param name="By">Who cleared them.</param>
public sealed record WorkflowNotesClearedPayload(WorkflowRunId Run, long Through, string By)
{
    /// <summary>The selected note sequences. When absent, the owner cleared the entire run through the newest note seen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<long>? Sequences { get; init; }
}
