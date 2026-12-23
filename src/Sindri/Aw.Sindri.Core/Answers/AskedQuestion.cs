using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Answers;

/// <summary>A question a node asked that nobody answered yet.</summary>
/// <param name="Sequence">The ledger sequence of the ask: the version an answer names.</param>
/// <param name="Payload">What was asked.</param>
public sealed record AskedQuestion(long Sequence, WorkflowQuestionPayload Payload)
{
    /// <summary>Which of the node's questions this is, counted from 1.</summary>
    public int Round { get; init; } = 1;
}
