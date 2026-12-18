using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The public form of 'workflow.notes.cleared' (issue 5368): the run only, so an open app reads Needs you again. Who cleared them stays in the ledger.</summary>
/// <param name="Run">The run.</param>
public sealed record WorkflowNotesClearedPublic(WorkflowRunId Run);
