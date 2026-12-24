using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>
/// The 'workflow.resume.requested' payload (issue 5252): persisted atomically under a unique key per question version before delivery, so two racing clients cannot both resume and a crash between recording and delivery can reconcile cleanly.
/// The answer text/choice stored here is scrubbed so secrets never land in the ledger.
/// </summary>
/// <param name="Run">The original waiting run.</param>
/// <param name="Node">The waiting 'ask_owner' node.</param>
/// <param name="QuestionSequence">The expected ledger sequence of the 'workflow.question' event.</param>
/// <param name="Text">The scrubbed free-text answer, or null when answering by choice.</param>
/// <param name="Choice">The scrubbed picked choice, or null when answering by text.</param>
/// <param name="By">Who answered (owner actor).</param>
/// <param name="DeliveryKey">Deterministic delivery key passed to the workflow engine for update deduplication.</param>
public sealed record WorkflowResumeIntentPayload(
    WorkflowRunId Run,
    NodeId Node,
    long QuestionSequence,
    string? Text,
    string? Choice,
    string By,
    string DeliveryKey)
{
    /// <summary>The item inside a 'for_each' body, or null for a node outside a loop.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Item { get; init; }

    /// <summary>The batch child workflow id for a loop item's question, or null for the run's own workflow.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BatchWorkflow { get; init; }

    /// <summary>The expected run occurrence/attempt, or null when unbound.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ExpectedAttempt { get; init; }

    /// <summary>The board card bound to this resume, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardId? Card { get; init; }

    /// <summary>The expected version of <see cref="Card"/>, or null when unbound.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ExpectedCardVersion { get; init; }

    /// <summary>The expected git branch for the worktree/card, or null when unbound.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ExpectedBranch { get; init; }

    /// <summary>The tracked worktree checked for <see cref="ExpectedBranch"/>, or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorktreeId? Worktree { get; init; }

    /// <summary>The 1-based claim attempt for this question version (null means 1).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ClaimAttempt { get; init; }
}
