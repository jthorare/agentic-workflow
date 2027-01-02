using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What an 'ask_owner' node asks, as <see cref="IQuestionPort"/> takes it.</summary>
/// <param name="Run">The run that asks.</param>
/// <param name="Node">The node that asks.</param>
/// <param name="Question">The question.</param>
/// <param name="Choices">The answers to pick from; empty when any text is an answer.</param>
/// <param name="Default">What the node answers when nobody does by <paramref name="TimeoutAt"/>, or null.</param>
/// <param name="TimeoutAt">When the node stops waiting, or null for never.</param>
public sealed record QuestionAsk(WorkflowRunId Run, NodeId Node, string Question, IReadOnlyList<string> Choices, string? Default, DateTimeOffset? TimeoutAt)
{
    /// <summary>The item's position inside a 'for_each' body (counted from 1) when the question is asked there; null for a node outside a loop.</summary>
    public int? Item { get; init; }

    /// <summary>The id of the workflow that waits for the answer when it is not the run's own (the batch's child workflow of a loop item); null for the run's own.</summary>
    public string? BatchWorkflow { get; init; }

    /// <summary>The agent session that asks, or null for an 'ask_owner' node.</summary>
    public LaunchId? Launch { get; init; }

    /// <summary>When the result file that asked was written, in Unix milliseconds; null with no <see cref="Launch"/>.</summary>
    public long? ResultWritten { get; init; }

    /// <summary>True when a question with choices also takes a typed answer.</summary>
    public bool FreeText { get; init; }

    /// <summary>True when only the owner at this computer may answer: no agent session, service or Mate.</summary>
    public bool HumanOnly { get; init; }

    /// <summary>The behaviour that was seen and led to the question (issue 5251), or null.</summary>
    public string? Observed { get; init; }

    /// <summary>The answer the asker recommends, or null. It is shown, never picked for the owner.</summary>
    public string? Recommended { get; init; }

    /// <summary>What the recommended answer costs, or null.</summary>
    public string? Tradeoff { get; init; }

    /// <summary>The verb the node takes once the question is answered ('push', 'comment'), or null when it declares none. A verb triage doesn't know as harmless makes the question high-risk.</summary>
    public string? Action { get; init; }

    /// <summary>The links and references behind the question, or null when it has none.</summary>
    public IReadOnlyList<string>? Proof { get; init; }
}
