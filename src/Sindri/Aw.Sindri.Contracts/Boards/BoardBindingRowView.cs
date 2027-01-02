namespace Aw.Sindri.Contracts.Boards;

/// <summary>One column-to-workflow binding configured on a board (GET /sindri/boards/{board}/bindings).</summary>
public sealed record BoardBindingRowView(
    string Id,
    string Board,
    string Column,
    string Event,
    string? ActionName,
    BoardBindingFilterView? Filter,
    string? Workflow,
    int WorkflowRevision,
    string? SpecHash,
    string? Repo,
    IReadOnlyDictionary<string, string>? InputMap,
    string? OutcomeDestination,
    bool Paused,
    bool Disabled,
    long Revision,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ColumnSkillView>? Skills = null);
