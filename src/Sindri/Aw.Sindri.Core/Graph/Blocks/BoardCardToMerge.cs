using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A merge a workflow step asks for.</summary>
/// <param name="Run">The run that asks.</param>
/// <param name="Card">The card whose pull request merges.</param>
/// <param name="Head">The commit that was proven and reviewed.</param>
/// <param name="ApprovalNode">The 'ask_owner' step where the owner said yes; null to merge on the board's own permission.</param>
/// <param name="ApproveChoice">The answer that means yes.</param>
public sealed record BoardCardToMerge(WorkflowRunId Run, BoardCardId Card, string Head, NodeId? ApprovalNode, string ApproveChoice);
