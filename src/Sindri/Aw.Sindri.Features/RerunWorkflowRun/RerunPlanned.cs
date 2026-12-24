using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>One accepted re-run: the source revision, the steps taken from the source run and the steps that run again.</summary>
internal sealed record RerunPlanned(WorkflowRecord Record, GraphSpec Spec, IReadOnlyList<NodeId> Restored, IReadOnlyList<NodeId> Again, IReadOnlyList<NodeRun> Rows);
