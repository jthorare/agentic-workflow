using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Projects.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One open question of a run, with what an answer names.</summary>
/// <param name="Run">The asking run: the waited one, or a run it called.</param>
/// <param name="Node">The asking node.</param>
/// <param name="Item">The loop item position, counted from 1, or null outside a loop.</param>
/// <param name="Ask">The question's version: its ledger sequence.</param>
/// <param name="Question">The question.</param>
/// <param name="Choices">The answers it takes; empty when it takes any text.</param>
/// <param name="Observed">What was seen that led to it, or null.</param>
/// <param name="Recommended">The choice the asker recommends, or null.</param>
/// <param name="FreeText">True when a question with choices also takes a typed answer.</param>
public sealed record WaitedQuestion(WorkflowRunId Run, NodeId Node, int? Item, long Ask, string Question, IReadOnlyList<string> Choices, string? Observed, string? Recommended, bool FreeText);
