using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Skills;

/// <summary>Where a skill session's question shows (issue 5895).</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The step.</param>
/// <param name="Item">The loop item, or null outside a loop.</param>
public sealed record SkillQuestionTarget(WorkflowRunId Run, NodeId Node, int? Item);
