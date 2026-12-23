using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>One red pull request a 'board_card_wake' node asks about.</summary>
/// <param name="Run">The run the node belongs to.</param>
/// <param name="Node">The node; an earlier run's answer for the same commit is read from its row.</param>
/// <param name="Pr">The pull request, as <see cref="Boards.BoardPr"/> writes it ('owner/repo#42').</param>
/// <param name="HeadSha">The commit its checks ran on.</param>
public sealed record BoardWakeAsk(WorkflowRunId Run, NodeId Node, string Pr, string HeadSha);
