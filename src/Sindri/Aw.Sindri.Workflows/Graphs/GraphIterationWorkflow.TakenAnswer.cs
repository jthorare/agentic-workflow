using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

// Which answer an item of the batch took (issue 5659).
internal sealed partial class GraphIterationWorkflow
{
    /// <summary>The answer an item of this batch took at a node, also after the batch ended; null when it took none. It tells a lost reply from a lost answer (issue 5659).</summary>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The item, counted from 1.</param>
    /// <returns>The answer as it was given, or null.</returns>
    [WorkflowQuery("taken-answer")]
    public GraphAnswerInput? TakenAnswer(string node, int item) => _answers.GetValueOrDefault((node, item));
}
