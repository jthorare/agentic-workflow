using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.binding.saved' (issue 5248): creates or updates a column-to-workflow binding pinning an approved workflow revision, spec hash and repo.</summary>
/// <param name="Id">The typed binding id.</param>
/// <param name="Board">The board id.</param>
/// <param name="Column">The board column watched by this binding.</param>
/// <param name="Event">The trigger event ('enter', 'exit' or 'action').</param>
/// <param name="ActionName">Explicit action name when Event is 'action', or null.</param>
/// <param name="Filter">Optional card filter.</param>
/// <param name="Workflow">The target workflow slug.</param>
/// <param name="WorkflowRevision">The pinned active workflow revision.</param>
/// <param name="SpecHash">The pinned spec hash ('sha256:...').</param>
/// <param name="Repo">The pinned repository, or null.</param>
/// <param name="InputMap">Optional card-to-workflow payload template map.</param>
/// <param name="OutcomeDestination">Optional target column moved to on success when the board has AutoMove enabled.</param>
/// <param name="Revision">Monotonic binding revision (starts at 1).</param>
public sealed record BoardBindingSaved(
    BoardBindingId Id,
    BoardId Board,
    string Column,
    string Event,
    string? ActionName,
    BoardBindingFilter? Filter,
    WorkflowSlug? Workflow,
    int WorkflowRevision,
    string? SpecHash,
    string? Repo,
    IReadOnlyDictionary<string, string>? InputMap,
    string? OutcomeDestination,
    long Revision)
{
    /// <summary>The column's skills, on <c language="text">board.column.rule.saved</c> only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BoardColumnSkill>? Skills { get; init; }

    /// <summary>With skills only: the column each outcome sends the card to, by the outcome's word. 'done' advances to the next skill first, then goes to the outcome destination when no route overrides it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? OutcomeRoutes { get; init; }

    /// <summary>How many times a card may enter the column on its own before a person has to move it (1 to 5); null is once.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxAutoEntries { get; init; }

    /// <summary>A person's words for the card's agent, on a column's rule only. Only a person writes them (issue 6858).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Guidance { get; init; }

    /// <summary>The workflows the column offers to the card's agent, on a column's rule only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<WorkflowSlug>? Workflows { get; init; }

    /// <summary>Memory names recalled into the column's brief (at most 5), on a column's rule only. Only a person writes them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? MemoryNames { get; init; }

    /// <summary>Maximum facts recalled into the column's brief (1 to 15; null is 5), on a column's rule only. Only a person writes it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MemoryLimit { get; init; }

    /// <summary>When the rule's workflow runs, on a column's rule that pins a workflow only; null on every other rule.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EnterWorkflowOrder? WorkflowOrder { get; init; }
}
