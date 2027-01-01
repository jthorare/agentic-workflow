namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One column-to-workflow binding configured on a board (GET /sindri/boards/{board}/bindings).</summary>
internal sealed record BoardBindingRowView(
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
    IReadOnlyList<ColumnSkillView>? Skills = null)
{
    // why: InputMap is a dictionary, which records compare by reference; a changed one comes with a new Revision
    internal bool Same(BoardBindingRowView other) => (this with { InputMap = null, Skills = null }) == (other with { InputMap = null, Skills = null });
}
