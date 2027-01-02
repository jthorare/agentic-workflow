using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>The 'workflow.question' payload (issue 2258, PR 9): an 'ask_owner' node asked; the question waits as a needs-you row until it is answered or its run ends.</summary>
/// <param name="Run">The run.</param>
/// <param name="Node">The 'ask_owner' node.</param>
/// <param name="Question">The question.</param>
/// <param name="Choices">The answers to pick from; empty when any text is an answer.</param>
/// <param name="Default">What the node answers at its timeout, or null.</param>
/// <param name="TimeoutAt">When the node stops waiting, or null for never.</param>
/// <param name="By">Who posted it, as the envelope's actor reads.</param>
public sealed record WorkflowQuestionPayload(WorkflowRunId Run, NodeId Node, string Question, IReadOnlyList<string> Choices, string? Default, DateTimeOffset? TimeoutAt, string By)
{
    /// <summary>The item's position inside a 'for_each' body (counted from 1) when the question is asked there; null otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Item { get; init; }

    /// <summary>The id of the workflow that waits for the answer when it is not the run's own (a loop batch's child); null otherwise.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BatchWorkflow { get; init; }

    /// <summary>The agent session that asked (a 'run_skill' step's 'waiting'); the answer is typed into it, not sent to the workflow (issue 5895). Null for an 'ask_owner' question.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LaunchId? Launch { get; init; }

    /// <summary>When the result file that asked was written, in Unix milliseconds: the same file never asks twice; null with no <see cref="Launch"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public long? ResultWritten { get; init; }

    /// <summary>True when a question with choices also takes a typed answer.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool FreeText { get; init; }

    /// <summary>True when only the owner at this computer may answer: no agent session, service or Mate.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool HumanOnly { get; init; }

    /// <summary>The behaviour that was seen and led to the question (issue 5251), or null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Observed { get; init; }

    /// <summary>The answer the asker recommends, or null. It is shown, never picked for the owner.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Recommended { get; init; }

    /// <summary>What the recommended answer costs, or null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Tradeoff { get; init; }

    /// <summary>The verb the asking node takes once the question is answered ('push', 'comment'), or null when the node declares none. Triage reads the risk from it first (<see cref="Triage.TriageRules"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Action { get; init; }

    /// <summary>The links and references behind the question, or null when it has none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Proof { get; init; }
}
