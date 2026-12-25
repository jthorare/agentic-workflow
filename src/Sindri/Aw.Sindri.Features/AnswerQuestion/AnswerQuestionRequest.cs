using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.AnswerQuestion;

/// <summary>Answer an 'ask_owner' node's question (POST /sindri/workflow-runs/{run}/nodes/{node}/answer, 'sindri answer'). Exactly one of <paramref name="Text"/> and <paramref name="Choice"/>, with an optional <see cref="Note"/>.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The 'ask_owner' node.</param>
/// <param name="Text">A free-text answer, or null.</param>
/// <param name="Choice">One of the node's choices, or null.</param>
/// <param name="Item">The item inside a 'for_each' body the answer is for, or null for a node outside a loop.</param>
/// <param name="By">Who answers: the caller's actor: 'human:&lt;client&gt;', 'session:launch:&lt;launch id&gt;' or 'session:&lt;client&gt;'.</param>
/// <param name="Ask">The version of the question the caller saw (its ledger sequence, 'ask.expect.ask' of the Home row), or null to answer whatever the node asks now (issue 5251).</param>
internal sealed record AnswerQuestionRequest(WorkflowRunId Run, NodeId Node, string? Text, string? Choice, string By, int? Item = null, long? Ask = null) : ICommand<AnswerQuestionResponse>
{
    /// <summary>Words to keep beside the answer, or null.</summary>
    public string? Note { get; init; }
}
