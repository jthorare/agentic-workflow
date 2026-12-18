using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'meta_gate_run' node asks aw-meta for.</summary>
/// <param name="RunId">The run that asks.</param>
/// <param name="Repo">The profile repo's name; the port finds the team whose config names that repo's directory.</param>
/// <param name="Pr">The pull request number.</param>
/// <param name="Action">The verb.</param>
/// <param name="Team">The team to use when several teams gate the repo; null to take the only one.</param>
public sealed record MetaGateAsk(WorkflowRunId RunId, string Repo, int Pr, MetaGateAction Action, string? Team);
