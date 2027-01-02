using System.Text.Json.Serialization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// A persisted column-to-workflow binding on a board (views.db 0020 'view_board_bindings', issue 5248):
/// binds an approved workflow revision, spec hash and repo to a board column event ('enter', 'exit' or 'action').
/// </summary>
/// <param name="Id">The typed binding id ('bnd_...').</param>
/// <param name="Board">The board id.</param>
/// <param name="Column">The board column watched by this binding.</param>
/// <param name="Event">The event kind ('enter', 'exit' or 'action').</param>
/// <param name="ActionName">Explicit action name when Event is 'action', or null.</param>
/// <param name="Filter">Optional card filter.</param>
/// <param name="Workflow">The target workflow slug.</param>
/// <param name="WorkflowRevision">The pinned active workflow revision.</param>
/// <param name="SpecHash">The pinned spec hash ('sha256:...'); edits that change the graph cannot inherit permissions.</param>
/// <param name="Repo">The pinned repository, or null.</param>
/// <param name="InputMap">Optional template map from workflow payload keys to card/board placeholders.</param>
/// <param name="OutcomeDestination">Optional column to move the card to on run success when the board has AutoMove enabled.</param>
/// <param name="Paused">True while paused.</param>
/// <param name="Disabled">True while disabled (existing cards, decisions and history remain intact).</param>
/// <param name="Revision">Monotonic binding revision (bumps on every edit or state change).</param>
/// <param name="UpdatedAt">When the binding last changed.</param>
public sealed record BoardBindingRow(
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
    bool Paused,
    bool Disabled,
    long Revision,
    DateTimeOffset UpdatedAt)
{
    /// <summary>The column's skills; not null on a column's own rule. They go out when a card enters, or after the rule's workflow asks for them when it pins one (<see cref="WorkflowOrder"/>).</summary>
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
