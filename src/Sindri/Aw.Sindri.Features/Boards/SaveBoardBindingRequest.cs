using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>Creates or updates a column-to-workflow binding on a board (issue 5248).</summary>
internal sealed record SaveBoardBindingRequest(
    string Board,
    string Column,
    string Event,
    string? Workflow,
    string? ActionName = null,
    BoardBindingFilter? Filter = null,
    IReadOnlyDictionary<string, string>? InputMap = null,
    string? OutcomeDestination = null,
    string? Id = null,
    IReadOnlyList<BoardColumnSkill>? Skills = null,
    int? MaxAutoEntries = null,
    IReadOnlyDictionary<string, string>? OutcomeRoutes = null) : ICommand<BoardBindingResponse>
{
    /// <summary>A person's words for the agent of a card in the column: null leaves them as they are, an empty text clears them.</summary>
    public string? Guidance { get; init; }

    /// <summary>The slugs of the workflows the column offers its agent: null leaves the list as it is, an empty one clears it.</summary>
    public IReadOnlyList<string>? Workflows { get; init; }

    /// <summary>Memory names recalled into the column's brief (at most 5): null leaves them as they are, an empty list clears both names and limit.</summary>
    public IReadOnlyList<string>? MemoryNames { get; init; }

    /// <summary>Maximum facts recalled into the column's brief (1 to 15): null leaves it as it is (default 5 at recall time).</summary>
    public int? MemoryLimit { get; init; }

    /// <summary>When true, explicitly clears both <see cref="MemoryNames"/> and <see cref="MemoryLimit"/>.</summary>
    public bool ClearMemoryNames { get; init; }

    /// <summary>When the column rule's workflow runs; it makes the request a save of the column's own rule.</summary>
    public EnterWorkflowOrder? WorkflowOrder { get; init; }

    /// <summary>Whether this saves the column's own rule, which may pin a workflow too. An empty <see cref="Workflow"/> takes the rule's workflow away, and null leaves it.</summary>
    internal bool IsColumnRule => Skills is not null || WorkflowOrder is not null || ClearsWorkflow || Guidance is not null || Workflows is not null
        || MemoryNames is not null || MemoryLimit is not null || ClearMemoryNames;

    internal bool PinsWorkflow => !string.IsNullOrWhiteSpace(Workflow);

    internal bool ClearsWorkflow => Workflow is not null && !PinsWorkflow;
}
