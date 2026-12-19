using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Triage;

/// <summary>A question's triage state (views.db 0021 'view_inbox_triage'), keyed by <see cref="TriageRules.KeyOf"/>.</summary>
/// <param name="Run">The run that asks.</param>
/// <param name="Node">The 'ask_owner' node.</param>
/// <param name="Item">The loop item, or null.</param>
/// <param name="State">Open, held or settled.</param>
/// <param name="Risk">The risk the question was classified with.</param>
/// <param name="Question">The question as the ledger holds it (already scrubbed).</param>
/// <param name="Choices">The answers on offer.</param>
/// <param name="AnsweredBy">Who answered, once settled; null before.</param>
/// <param name="UpdatedAt">When the row last changed.</param>
/// <param name="Attempt">The triage attempt, from 1; each owner reopen adds one. The triage run's number comes from the key and the attempt, so a reopen starts a new run and a repeat of the same attempt is a dedupe.</param>
/// <param name="OwnerCleared">True once the owner reopened a held row: triage may then answer it although its risk is high. Only the owner's reopen sets it.</param>
public sealed record InboxTriageRow(WorkflowRunId Run, NodeId Node, int? Item, TriageState State, TriageRisk Risk, string Question, IReadOnlyList<string> Choices, string? AnsweredBy, DateTimeOffset UpdatedAt, int Attempt = 1, bool OwnerCleared = false);
