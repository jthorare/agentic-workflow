using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>What the pass over ended runs keeps between calls. Only the pass reads and writes it, one call at a time; a restart reads the ledger again.</summary>
internal sealed class AnswerRerunPass
{
    /// <summary>The last ledger sequence read.</summary>
    internal long Cursor { get; set; }

    /// <summary>The ended runs not dealt with yet; one whose start failed for now stays here.</summary>
    internal HashSet<WorkflowRunId> Pending { get; } = [];
}
